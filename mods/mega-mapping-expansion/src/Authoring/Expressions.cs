using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using MegaMappingExpansion.Api;

namespace MegaMappingExpansion.Construction
{
    internal sealed partial class PlacementCompiler
    {
        private int serial;
        private string Unique(){if(++serial>65536)throw new InvalidDataException("Too many shorthand nodes");return "auto."+serial;}
        private static XElement E(string name,params string[] pairs)
        {
            var e=new XElement(name);
            for(int i=0;i<pairs.Length;i+=2)if(pairs[i+1]!=null)e.SetAttributeValue(pairs[i],pairs[i+1]);
            return e;
        }
        private string ExprNode(string op,string inputs=null,string source=null,string kind=null,string value=null)
        {
            string key=Unique();
            Section("Graph").Add(E("Node","id",key,"op",op,"inputs",inputs,"source",source,"kind",kind,"value",value));
            return key;
        }
        private readonly HashSet<string> conditions=new HashSet<string>();
        private readonly Dictionary<string,string> aliases=new Dictionary<string,string>();
        private readonly Dictionary<string,string> expressions=new Dictionary<string,string>();
        private string Expression(string text)
        {
            if(text.StartsWith("{")&&text.EndsWith("}"))text=text.Substring(1,text.Length-2);
            string key;
            if(conditions.Contains(text))return text;
            if(expressions.TryGetValue(text,out key))return key;
            try{return expressions[text]=new Formula(this,text).Parse();}
            catch(Exception ex){throw new InvalidDataException("Expression {"+text+"}: "+ex.Message,ex);}
        }
        private string Display(string text)
        {
            var inputs=new List<string>();string pattern="";int start=0;
            foreach(System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(text,@"\{([^{}]+)\}")){
                string v=m.Groups[1].Value,format=null;
                var fmt=System.Text.RegularExpressions.Regex.Match(v,@":(mm:ss|percent|0+(?:\.0+)?)$");
                if(fmt.Success){v=v.Substring(0,fmt.Index);format=fmt.Groups[1].Value;}
                pattern+=text.Substring(start,m.Index-start)+"{"+inputs.Count+"}";
                inputs.Add(ExprNode("display",Expression(v),format));start=m.Index+m.Length;
            }
            if(inputs.Count==1&&pattern=="{0}"&&start==text.Length)return inputs[0];
            return ExprNode("template",ExprNode("constant",null,null,"Text",pattern+text.Substring(start))+";"+string.Join(";",inputs));
        }
        internal void CompileBindings()
        {
            foreach(var p in root.Elements("Components").Elements("Component").ToArray()){
                string key=(string)p.Attribute("id"),kind=(string)p.Attribute("kind");
                foreach(var field in p.Elements("Value").ToArray()){
                    string text=(string)field.Attribute("value"),name=(string)field.Attribute("name");
                    if(text==null||!text.Contains("{")||text.Contains("$"+"{"))continue;
                    var d=registry.Require(kind).Fields.FirstOrDefault(x=>x.Name==name);
                    if(d==null||!d.Bindable)continue;
                    bool label=d.Kind==SceneValueKind.Text;
                    if(label&&!System.Text.RegularExpressions.Regex.IsMatch(text,@"\{[a-zA-Z_][^{}]*\}"))continue;
                    if(!label&&(!text.StartsWith("{")||!text.EndsWith("}")))continue;
                    string expr=label?Display(text):Expression(text);
                    if(d.Kind==SceneValueKind.Number)expr=ExprNode("number",expr);
                    if(d.Kind==SceneValueKind.Integer)expr=ExprNode("integer",expr);
                    Bind(expr,key+"/"+name);field.Remove();
                }
            }
            foreach(var binding in root.Elements("Bindings").Elements("Bind")){
                string target=Attr(binding,"target");var parts=target.Split('/');
                if(parts.Length==2&&new[]{"rotation","scale","position"}.Contains(parts[1])&&root.Elements("Components").Elements().Any(c=>Attr(c,"id")==parts[0]+".pose"))
                    binding.SetAttributeValue("target",parts[0]+".pose/"+parts[1]);
            }
            foreach(var rule in root.Elements("Rules").Elements("Rule").Concat(root.Elements("Trees").Elements("Tree")))
                {
                    if(rule.Attribute("when")!=null)rule.SetAttributeValue("condition",Expression(Take(rule,"when")));
                    if(rule.Name=="Rule"){
                        if(rule.Attribute("id")==null)rule.SetAttributeValue("id",Unique());
                        foreach(var step in rule.Elements().Where(s=>s.Name!="Action").ToArray())step.ReplaceWith(ActionElement(step));
                    }
                }
            foreach(var a in root.Descendants("Action").Where(x=>x.Attribute("value")!=null).ToArray()){
                var v=(string)a.Attribute("value");if(!v.StartsWith("{")||!v.EndsWith("}"))continue;
                a.SetAttributeValue("source",Expression(v));a.Attribute("value").Remove();
            }
        }
        private sealed class Formula
        {
            private readonly PlacementCompiler c;
            private readonly string[] tokens;
            private int index,depth;
            private static readonly System.Text.RegularExpressions.Regex Lexer=new System.Text.RegularExpressions.Regex(
                @"\G\s*([0-9]+(?:\.[0-9]*)?(?:[eE][+-]?[0-9]+)?|\.[0-9]+|#[a-fA-F0-9]+|'[^']*'|[a-zA-Z_][a-zA-Z0-9_.]*(?:-[a-zA-Z_][a-zA-Z0-9_.]*)*|==|!=|>=|<=|&&|\|\||[-+*/!?():,<>])");
            private static readonly string[][] Levels={new[]{"or","||"},new[]{"and","&&"},new[]{"==","!="},new[]{"<",">","<=",">=","lt","gt","le","ge"},new[]{"+","-"},new[]{"*","/"}};
            internal Formula(PlacementCompiler owner,string text)
            {
                c=owner;text=text.Trim();
                if(text.Length==0||text.Length>2048)throw new InvalidDataException("Expected 1..2048 characters");
                var list=new List<string>();
                for(int pos=0;pos<text.Length;){
                    var match=Lexer.Match(text,pos);
                    if(!match.Success||list.Count>=256)throw new InvalidDataException("Unexpected token at "+pos);
                    list.Add(match.Groups[1].Value);pos+=match.Length;
                }
                tokens=list.ToArray();
            }
            private string Peek{get{return index<tokens.Length?tokens[index]:"";}}
            private string Next(){if(index==tokens.Length)throw new InvalidDataException("Missing operand");return tokens[index++];}
            private bool Eat(string value){if(Peek!=value)return false;index++;return true;}
            private void Expect(string value){if(!Eat(value))throw new InvalidDataException("Expected "+value);}
            internal string Parse(){var n=Read();if(Peek!="")throw new InvalidDataException("Unexpected "+Peek);return n;}
            private string Op(string op,params string[] args){return c.ExprNode(op,string.Join(";",args));}
            private string Num(string value){return Op("coerce",value);}
            private string Lit(string kind,string value){return c.ExprNode("constant",null,null,kind,value);}
            private string Read()
            {
                if(++depth>24)throw new InvalidDataException("Formula too deep");
                string v=Binary(0);
                if(Eat("?")){var a=Read();Expect(":");v=Op("select",v,Num(a),Num(Read()));}
                depth--;return v;
            }
            private string Binary(int level)
            {
                if(level==Levels.Length)return Atom();
                string a=Binary(level+1);
                while(Levels[level].Contains(Peek)){
                    string op=Next(),b=Binary(level+1);
                    if(level<2){a=Op(level==0?"or":"and",a,b);continue;}
                    string code=op=="+"?"add":op=="-"?"subtract":op=="*"?"multiply":op=="/"?"divide":level==2?"flexEqual":
                        op=="<"||op=="lt"||op==">="||op=="ge"?"less":"greater";
                    a=Op(code,Num(a),Num(b));
                    if(op=="!="||op=="<="||op==">="||op=="ge"||op=="le")a=Op("not",a);
                }
                return a;
            }
            private string Input(string key)
            {
                string alias;if(c.aliases.TryGetValue(key,out alias))key=alias;
                return c.conditions.Contains(key)?key:c.ExprNode("input",null,key);
            }
            private string Atom()
            {
                if(Eat("not")||Eat("!"))return Op("not",Atom());
                if(Eat("-"))return Op("multiply",Num(Atom()),Lit("Number","-1"));
                if(Eat("(")){string inner=Read();Expect(")");return inner;}
                string v=Next();
                if(v[0]=='\'')return Lit("Text",v.Substring(1,v.Length-2));
                if(v[0]=='#')return Lit("Color",v);
                if(char.IsDigit(v[0])||v[0]=='.')return Lit("Number",v);
                if(v=="true"||v=="false")return Lit("Boolean",v);
                if(!Eat("(")){
                    if(v=="node"&&Eat(":"))return Next();
                    if((v=="variable"||v=="actor")&&Eat(":"))v+=":"+Next();
                    return Input(v);
                }
                if(v=="inside"||v=="hasItem"||v=="equipped"||v=="touching"||v=="property"||v=="signal"){
                    string key=Next().Trim('\'');
                    if(v=="property"){Expect(",");key+="/"+Next();}
                    Expect(")");
                    if(v=="touching"&&key.Contains(":")){
                        string sensor=c.Unique();c.Part(sensor+".pose","transform","screen","0");
                        c.Part(sensor,"sensor","transform",sensor+".pose","shape","surface","phase","scene","selection",key);
                        key=sensor;
                    }
                    return Input(key+(v=="hasItem"?".owned":v=="equipped"?".equipped":v=="inside"||v=="touching"?".touching":""));
                }
                if(v=="visited"||v=="chance"||v=="near"||v=="distance"||v=="illuminated"||v=="lookingAt"||v=="visibleTo"||v=="inCone"||v=="approaching"||v=="receding"||v=="brightness"||v=="nearest"||v=="dark"||v=="leftOf"||v=="rightOf"){
                    var args=new List<string>();do{args.Add(Next().Trim('\''));}while(Eat(","));Expect(")");
                    return c.SpatialInput(v,args.ToArray());
                }
                var values=new List<string>();
                if(!Eat(")")){do{values.Add(Read());}while(Eat(","));Expect(")");}
                var a=values.ToArray();
                if(v=="between"&&a.Length==3)return Op("not",Op("or",Op("less",Num(a[0]),Num(a[1])),Op("greater",Num(a[0]),Num(a[2]))));
                if(v=="fallback"&&a.Length==2)return Op("select",Op("available",a[0]),a[0],a[1]);
                if(v=="onScreen"&&a.Length==1)return Op("flexEqual",Num(Input("player.screen")),Num(a[0]));
                if(!" min max clamp abs floor round lerp vec vector x y length normalize dot angle sin cos sign number integer power smooth spring remap wrap available quality smoothstep inverseLerp noise pulse direction angleBetween lookAt ".Contains(" "+v+" "))throw new InvalidDataException("Unknown function "+v);
                return Op(v=="min"?"minimum":v=="max"?"maximum":v=="vec"?"vector":v,a);
            }
        }
    }
}
