using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using MegaMappingExpansion.Api;

namespace MegaMappingExpansion.Construction
{
    internal sealed partial class NativeRenderer
    {
        private struct FrameCost
        {
            internal long Ticks,Bytes;
            internal int Draws,Culled,Quads;
        }
        private sealed class ObjectCost
        {
            internal long Ticks,Peak;
            internal int Count;
        }
        private readonly FrameCost[] history23=new FrameCost[120];
        private readonly Dictionary<string,ObjectCost> costs=new Dictionary<string,ObjectCost>();
        private int historyIndex;
        private long memoryStart;
        private FrameCost cost;
        internal bool ProfileEnabled;
        private static readonly Func<long> Allocated=ReadAllocator();
        private static Func<long> ReadAllocator()
        {
            var method=typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread",Type.EmptyTypes);
            return method==null?null:(Func<long>)Delegate.CreateDelegate(typeof(Func<long>),method);
        }
        private static long UsedBytes(){return Allocated==null?GC.GetTotalMemory(false):Allocated();}
        private void BeginCost()
        {
            if(!ProfileEnabled){memoryStart=0;return;}
            long bytes=UsedBytes();
            if(memoryStart!=0){
                cost.Bytes=bytes-memoryStart;cost.Quads=QuadDrawCalls;history23[historyIndex++%history23.Length]=cost;
            }
            memoryStart=bytes;cost=new FrameCost();
        }
        private void RecordCost(string id,long start)
        {
            long elapsed=System.Diagnostics.Stopwatch.GetTimestamp()-start;
            cost.Ticks+=elapsed;cost.Draws++;
            ObjectCost record;
            if(!costs.TryGetValue(id,out record))costs.Add(id,record=new ObjectCost());
            record.Count++;record.Ticks+=elapsed;record.Peak=Math.Max(record.Peak,elapsed);
        }
        private static string Millis(long ticks){return (ticks*1000d/System.Diagnostics.Stopwatch.Frequency).ToString("0.000",CultureInfo.InvariantCulture);}
        internal IEnumerable<string> Costs()
        {
            yield return "CPU, inclusive draw calls (ms) · "+(Allocated==null?"heap delta":"thread allocations");
            foreach(var pair in costs.OrderByDescending(c=>c.Value.Ticks).Take(12)){
                var c=pair.Value;yield return pair.Key+"  avg "+Millis(c.Ticks/c.Count)+"  peak "+Millis(c.Peak)+"  x"+c.Count;
            }
            for(int i=1;i<=Math.Min(historyIndex,history23.Length);i++){
                var f=history23[(historyIndex-i)%history23.Length];
                yield return "-"+i+"  "+Millis(f.Ticks)+" ms, "+f.Bytes+" B, "+f.Draws+" draws, "+f.Culled+" culled, "+f.Quads+" batches";
            }
        }
        private readonly Dictionary<string,Dictionary<int,CompiledComponent[]>> commandCache=new Dictionary<string,Dictionary<int,CompiledComponent[]>>();
        private CompiledComponent[] Commands(string layer,int screen)
        {
            Dictionary<int,CompiledComponent[]> rooms;
            if(!commandCache.TryGetValue(layer,out rooms))commandCache.Add(layer,rooms=new Dictionary<int,CompiledComponent[]>());
            CompiledComponent[] result;
            if(!rooms.TryGetValue(screen,out result)){
                result=MergeLayer(layer,screen).ToArray();rooms.Add(screen,result);
            }
            return result;
        }
        private void WarmNeighbors(int screen)
        {
            if(screen==preparedRoom)return;
            preparedRoom=screen;
            foreach(string layer in layerNames)for(int n=Math.Max(1,screen-1);n<=screen+1;n++)Commands(layer,n);
        }
        private int preparedRoom=-1;
        private string[] layerNames=new string[0];
    }
}
