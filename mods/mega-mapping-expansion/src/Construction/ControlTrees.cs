using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Serialization;
using JKRuntime.World;
using MegaMappingExpansion.Api;

namespace MegaMappingExpansion.Construction
{
    public sealed class ControlTreeData
    {
        [XmlAttribute("screen")] public int Screen { get; set; }
        public ControlTreeData() { Retrigger = "ignore"; Nodes = new ControlNodeData[0]; Clock=SceneClock.Gameplay; }
        [XmlAttribute("id")] public string Id { get; set; }
        [XmlAttribute("event")] public string Event { get; set; }
        [XmlAttribute("cutscene")] public bool Cutscene {get;set;}
        [XmlAttribute("skippable")] public bool Skippable {get;set;}
        [XmlAttribute("stopEvent")] public string StopEvent { get; set; }
        [XmlAttribute("condition")] public string Condition { get; set; }
        [XmlAttribute("channel")] public string Channel {get;set;}
        [XmlAttribute("sessionFlag")] public string SessionFlag {get;set;}
        [XmlAttribute("cancelRoom")] public int CancelRoom {get;set;}
        [XmlAttribute("retrigger")] public string Retrigger { get; set; }
        [XmlAttribute("once")] public bool Once { get; set; }
        [XmlAttribute("clock")] public SceneClock Clock { get; set; }
        [XmlElement("Node")] public ControlNodeData[] Nodes { get; set; }
    }
    public sealed class ControlNodeData
    {
        public ControlNodeData() { Nodes = new ControlNodeData[0]; }
        [XmlAttribute("op")] public string Operation { get; set; }
        [XmlAttribute("source")] public string Source { get; set; }
        [XmlAttribute("target")] public string Target { get; set; }
        [XmlAttribute("seconds")] public double Seconds { get; set; }
        [XmlAttribute("count")] public int Count { get; set; }
        [XmlElement("Node")] public ControlNodeData[] Nodes { get; set; }
        [XmlElement("Action")] public ActionData Action { get; set; }
    }
    internal sealed class ControlInstruction
    {
        internal ControlNodeData Data;
        internal int[] Children;
    }
    internal sealed class ControlProgram
    {
        internal ControlTreeData Definition;
        internal ControlInstruction[] Code;
        internal WorldTreeProgram Execution;
        internal WorldTreeState State = new WorldTreeState();
        internal SceneEventSample Cause;
    }
    internal sealed partial class SceneProgram
    {
        private static readonly HashSet<string> sessionFlags=new HashSet<string>(StringComparer.Ordinal);
        private readonly Queue<KeyValuePair<ControlProgram,SceneEventSample>> waitingTrees=new Queue<KeyValuePair<ControlProgram,SceneEventSample>>();
        private string SessionKey(ControlProgram tree){return Definition.SaveId+"\n"+tree.Definition.SessionFlag;}
        private ControlProgram[] trees = new ControlProgram[0];
        internal void CancelPlayerTrees()
        {
            foreach(var tree in trees.Where(t=>t.State.Result==WorldTreeResult.Running&&t.Code.Any(n=>n.Data.Action!=null&&new[]{"capturePlayer","releasePlayer","setPlayerVelocity","addPlayerVelocity"}.Contains(n.Data.Action.Operation))))
                FinishTree(tree,WorldTreeResult.Cancelled);
        }
        private void PrepareTrees()
        {
            if (Definition.Trees == null || Definition.Trees.Length > SceneLimits.Trees) throw new InvalidDataException("Scene supports at most "+SceneLimits.Trees+" control trees");
            var definitions = new Dictionary<string, ControlTreeData>(StringComparer.Ordinal);
            foreach (var tree in Definition.Trees)
            {
                if (tree == null || tree.Screen<0 || tree.Screen>4096 || string.IsNullOrWhiteSpace(tree.Id) || definitions.ContainsKey(tree.Id) || tree.Nodes == null || tree.Nodes.Length != 1
                    || !Enum.IsDefined(typeof(SceneClock),tree.Clock) || (tree.Retrigger != "ignore" && tree.Retrigger != "restart" && tree.Retrigger!="queue" && tree.Retrigger!="replace") || (tree.Event != null && tree.Event == tree.StopEvent)) throw new InvalidDataException("Control tree requires a unique ID, one root and valid retrigger policy");
                if (!string.IsNullOrEmpty(tree.Condition) && Graph.Describe(tree.Condition).Kind != SceneValueKind.Boolean) throw new InvalidDataException(tree.Id + ": condition must be boolean");
                definitions.Add(tree.Id, tree);
            }
            int total = 0; var compiled = new List<ControlProgram>();
            foreach (var definition in definitions.Values.OrderBy(t => t.Id, StringComparer.Ordinal))
            {
                var code = new List<ControlInstruction>(); CompileControl(definition.Nodes[0], definitions, code, new HashSet<string> { definition.Id }, 0);
                total += code.Count; if (total > SceneLimits.TreeNodes) throw new InvalidDataException("Scene control trees exceed "+SceneLimits.TreeNodes+" expanded nodes");
                var program = new ControlProgram { Definition=definition, Code=code.ToArray() };
                program.Execution = new WorldTreeProgram(program.Code.Select(n => {
                    WorldTreeOp op = n.Data.Operation == "sequence" ? WorldTreeOp.Sequence : n.Data.Operation == "selector" ? WorldTreeOp.Selector : n.Data.Operation == "parallel" ? WorldTreeOp.Parallel
                        : n.Data.Operation == "repeat" ? WorldTreeOp.Repeat : n.Data.Operation == "invert" ? WorldTreeOp.Invert : WorldTreeOp.Leaf;
                    return new WorldTreeInstruction(op, n.Children, n.Data.Count);
                }).ToArray());
                compiled.Add(program);
                if (!string.IsNullOrEmpty(definition.Event)) ruleLeases.Add(Signals.SubscribeEvent(definition.Event, sample => StartTree(program, sample)));
                if (!string.IsNullOrEmpty(definition.StopEvent)) ruleLeases.Add(Signals.SubscribeEvent(definition.StopEvent, sample => FinishTree(program, WorldTreeResult.Cancelled)));
                foreach (var group in program.Code.Select((n, i) => new { Node=n, Index=i }).Where(n => n.Node.Data.Operation == "waitEvent").GroupBy(n => n.Node.Data.Target))
                {
                    var indices = group.Select(n => n.Index).ToArray();
                    ruleLeases.Add(Signals.SubscribeEvent(group.Key, sample => {
                        if (program.State.Result == WorldTreeResult.Running) foreach (int index in indices) if (program.State.Nodes[index].Armed) program.State.Nodes[index].Signalled = true;
                    }));
                }
            }
            trees = compiled.ToArray();
        }
        private int CompileControl(ControlNodeData source, Dictionary<string, ControlTreeData> definitions, List<ControlInstruction> code, HashSet<string> calls, int depth)
        {
            if (source == null || depth > 32 || code.Count >= 1024) throw new InvalidDataException("Control tree exceeds depth 32 or 1024 nodes");
            if (source.Operation == "call")
            {
                ControlTreeData target; if (source.Target == null || !definitions.TryGetValue(source.Target, out target) || !calls.Add(source.Target)) throw new InvalidDataException("Unknown or recursive control subtree");
                int root = CompileControl(target.Nodes[0], definitions, code, calls, depth + 1); calls.Remove(source.Target); return root;
            }
            var instruction = new ControlInstruction { Data=source, Children=new int[0] }; int index=code.Count; code.Add(instruction);
            if (new[] { "sequence", "selector", "parallel", "repeat", "invert" }.Contains(source.Operation))
            {
                if (source.Nodes == null || source.Nodes.Length < 1 || source.Nodes.Length > 64 || ((source.Operation == "repeat" || source.Operation == "invert") && source.Nodes.Length != 1)
                    || source.Count < 0 || source.Count > 1000000 || source.Action != null) throw new InvalidDataException("Invalid control composite");
                instruction.Children = source.Nodes.Select(n => CompileControl(n, definitions, code, calls, depth + 1)).ToArray();
            }
            else
            {
                if (source.Nodes != null && source.Nodes.Length != 0) throw new InvalidDataException("Control leaf cannot contain nodes");
                switch (source.Operation)
                {
                    case "wait": if (!SceneValue.Finite(source.Seconds) || source.Seconds < 0 || source.Seconds > 86400) throw new InvalidDataException("Wait needs finite seconds in 0..86400"); break;
                    case "waitEvent": if (string.IsNullOrWhiteSpace(source.Target) || source.Target.Length > 128) throw new InvalidDataException("WaitEvent needs an event ID"); break;
                    case "check": case "waitCondition": if (Graph.Describe(source.Source).Kind != SceneValueKind.Boolean) throw new InvalidDataException("Control condition must be boolean"); break;
                    case "action": ValidateAction(source.Action); break;
                    case "clear": break;
                    default: throw new InvalidDataException("Unknown control operation: " + source.Operation);
                }
            }
            return index;
        }
        private void StartTree(ControlProgram tree, SceneEventSample cause)
        {
            RefreshGraph();
            if(tree.Definition.Screen!=0&&(cause==null||tree.Definition.Screen!=cause.Screen))return;
            if (tree.State.Result == WorldTreeResult.Faulted || (tree.Definition.Once && tree.State.Fired) || (!string.IsNullOrEmpty(tree.Definition.Condition) && (!Graph.Available(tree.Definition.Condition)||Graph.Read(tree.Definition.Condition).X == 0))) return;
            var def=tree.Definition;
            if(!string.IsNullOrEmpty(def.SessionFlag))lock(sessionFlags)if(sessionFlags.Contains(SessionKey(tree)))return;
            if(def.CancelRoom!=0&&def.CancelRoom!=CurrentRoom)return;
            if(tree.State.Result==WorldTreeResult.Running||!string.IsNullOrEmpty(def.Channel)){
                foreach(var active in trees){
                    if(active!=tree&&(string.IsNullOrEmpty(def.Channel)||active.Definition.Channel!=def.Channel))continue;
                    if(active.State.Result!=WorldTreeResult.Running)continue;
                    if(def.Retrigger=="ignore")return;
                    if(def.Retrigger=="queue"){
                        if(waitingTrees.Count<256)waitingTrees.Enqueue(new KeyValuePair<ControlProgram,SceneEventSample>(tree,cause));
                        return;
                    }
                    FinishTree(active,WorldTreeResult.Cancelled);
                }
            }
            tree.Cause=cause; tree.State.Nodes=new WorldTreeNodeState[tree.Code.Length]; tree.State.Result=WorldTreeResult.Running; tree.State.Fired=true;
        }
        private void FinishTree(ControlProgram tree, WorldTreeResult result)
        {
            for (int i=0;i<tree.Code.Length;i++) CancelOwner(TreeOwner(tree,i));
            bool running=tree.State.Result==WorldTreeResult.Running;
            tree.State.Result=result; tree.State.Nodes=null;
            if(running&&result!=WorldTreeResult.Success&&tree.Definition.Channel!=null&&tree.Definition.Channel.StartsWith("clip.",StringComparison.Ordinal)){
                foreach(var n in tree.Code){
                    List<Command> cmds;
                    if(n.Data.Action==null||!preparedCommands.TryGetValue(n.Data.Action,out cmds))continue;
                    foreach(var cmd in cmds)if(cmd.Key!=null){Observe(cmd.Key+"active",SceneValue.Boolean(false));Properties.Remove("command",cmd.Key);}
                }
            }
            if(running&&tree.Definition.Cutscene){
                foreach(var n in tree.Code){
                    var a=n.Data.Action;if(a==null||!a.Target.StartsWith(tree.Definition.Id+".local.",StringComparison.Ordinal))continue;
                    if(policies.Contains(a.Target))Observe(a.Target+".override",SceneValue.Number(-1));
                    List<Command> cmds;if(preparedCommands.TryGetValue(a,out cmds))foreach(var cmd in cmds)if(cmd.Key!=null){Observe(cmd.Key+"active",SceneValue.Boolean(false));Properties.Remove("command",cmd.Key);}
                }
                if(variableDefinitions.ContainsKey(tree.Definition.Id+".speaking"))SetVariable(tree.Definition.Id+".speaking",SceneValue.Boolean(false));
                StepPolicies(0);Cue(tree.Definition.Id,result==WorldTreeResult.Success?"completed":"cancelled",tree.Cause==null?CurrentRoom:tree.Cause.Screen);
            }
        }
        private static string TreeOwner(ControlProgram tree, int node) { return "tree:" + tree.Definition.Id + ":" + node; }
        private void ResetBranch(ControlProgram tree, int node)
        {
            CancelOwner(TreeOwner(tree,node)); tree.State.Nodes[node]=new WorldTreeNodeState(); foreach (int child in tree.Code[node].Children) ResetBranch(tree,child);
        }
        internal void SkipScenes(bool force)
        {
            foreach(var tree in trees)if(tree.Definition.Cutscene&&tree.State.Result==WorldTreeResult.Running&&(force||tree.Definition.Skippable&&!Blocks("skip")))FinishTree(tree,WorldTreeResult.Cancelled);
        }
        private void TickControlTrees(double gameplayDelta,double presentationDelta)
        {
            // only revisit requests that were waiting at the start of this tick
            for(int i=waitingTrees.Count;i>0;i--){
                var request=waitingTrees.Dequeue();StartTree(request.Key,request.Value);
            }
            int budget=8192;
            foreach (var tree in trees)
            {
                if(tree.Definition.CancelRoom!=0&&tree.Definition.CancelRoom!=CurrentRoom&&tree.State.Result==WorldTreeResult.Running){FinishTree(tree,WorldTreeResult.Cancelled);continue;}
                if(tree.Definition.Cutscene&&tree.State.Result==WorldTreeResult.Running&&tree.Definition.Screen!=0&&tree.Definition.Screen!=CurrentRoom){FinishTree(tree,WorldTreeResult.Cancelled);continue;}
                if (tree.State.Result != WorldTreeResult.Running || (tree.Definition.Clock==SceneClock.Gameplay?gameplayDelta:presentationDelta)<=0) continue;
                try
                {
                    WorldTreeLeaf leaf=delegate(int index, ref WorldTreeNodeState state, ref int remaining) { return EvaluateControl(tree,index,ref state); };
                    var result=tree.Execution.Step(tree.State,0,ref budget,leaf,index=>ResetBranch(tree,index));
                    if (result != WorldTreeResult.Running) FinishTree(tree,result);
                }
                catch (Exception error)
                {
                    FinishTree(tree,WorldTreeResult.Faulted); if (logicErrors.Count==64) logicErrors.RemoveAt(0); logicErrors.Add(tree.Definition.Id + ": " + error.GetBaseException().Message);
                }
            }
        }
        private WorldTreeResult EvaluateControl(ControlProgram tree, int index, ref WorldTreeNodeState state)
        {
            RefreshGraph();
            var node=tree.Code[index].Data;
            switch (node.Operation)
            {
                case "wait": double time=Clock(tree.Definition.Clock);if (state.Result==WorldTreeResult.Idle) state.Started=time; return time-state.Started+1e-9>=node.Seconds ? WorldTreeResult.Success : WorldTreeResult.Running;
                case "waitEvent": state.Armed=true; return state.Signalled ? WorldTreeResult.Success : WorldTreeResult.Running;
                case "check": return Graph.Available(node.Source)&&Graph.Read(node.Source).X!=0 ? WorldTreeResult.Success : WorldTreeResult.Failure;
                case "waitCondition": return Graph.Available(node.Source)&&Graph.Read(node.Source).X!=0 ? WorldTreeResult.Success : WorldTreeResult.Running;
                case "action":
                    if(!Execute(node.Action,TreeOwner(tree,index),tree.Cause))return WorldTreeResult.Failure;
                    if(node.Action.Operation=="set"&&node.Action.Target==tree.Definition.SessionFlag&&ReadVariable(node.Action.Target).X!=0)
                        lock(sessionFlags)sessionFlags.Add(SessionKey(tree));
                    return WorldTreeResult.Success;
                case "clear": for(int i=0;i<tree.Code.Length;i++)CancelOwner(TreeOwner(tree,i)); break;
                default: throw new InvalidOperationException("Unknown control leaf");
            }
            return WorldTreeResult.Success;
        }
        internal string[] InspectTrees() { return trees.Select(t=>t.Definition.Id + ": " + t.State.Result).ToArray(); }
    }
}
