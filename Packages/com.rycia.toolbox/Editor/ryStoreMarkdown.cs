using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace Rycia.Toolbox
{
    // The clipboard and the sidecar use Markdown. Only the IMGUI preview uses Unity rich text.
    internal static class StoreMarkdown
    {
        static Regex Pattern(string re)=>new(re,RegexOptions.IgnoreCase|RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(250));
        static readonly Regex Html=Pattern(@"<(?:p|div|ul|ol|h[1-6]|strong|b|br|em|i|a|img|pre|blockquote|table|span|hr|figure|code|u|s|del|strike)(?=\s|/?>)");
        static readonly Regex Element=Pattern(@"<!--[\s\S]*?-->|<(/?)([a-z][\w:-]*)\b([^<>]*)>");
        static readonly Regex Attribute=Pattern(@"\b(href|src|alt|start)\s*=\s*(?:""([^""]*)""|'([^']*)'|([^\s>]+))");
        static readonly Regex Link=Pattern(@"(!?)\[([^\]\n]{0,1024})\]\(([^)\n]{1,4096})\)");
        static readonly Regex Inline=Pattern(@"`([^`\n]+)`|(\*\*|__|~~|\*|(?<!\w)_)(?=\S)(.+?)(?<=\S)\2");
        static readonly Regex Heading=Pattern(@"^(#{1,6})\s+(.+)");
        static readonly Regex Bullet=Pattern(@"^(\s*)[-+*]\s+");

        public static string FromStore(string source)
        {
            if (string.IsNullOrEmpty(source) || source.TrimStart().StartsWith("```") || !Html.IsMatch(source)) return source;
            if (source.Length>256*1024) throw new ArgumentException("Description too large.");
            var output=new StringBuilder();
            var lists=new Stack<int>();
            var urls=new Stack<string>();
            bool pre=false,header=false,quote=false;
            int offset=0,columns=0;
            string skip=null;
            void Lines(int count)
            {
                if (output.Length==0) return;
                for (int i=output.Length-1;i>=0 && output[i]=='\n' && count>0;i--) count--;
                if (count>0) output.Append('\n',count);
            }
            void Content(string text)
            {
                if (skip!=null || text.Length==0 || (!pre && text.Contains('\n') && string.IsNullOrWhiteSpace(text))) return;
                output.Append(WebUtility.HtmlDecode(text).Replace('\u00a0',' '));
            }
            foreach (Match tag in Element.Matches(source))
            {
                Content(source.Substring(offset,tag.Index-offset));
                offset=tag.Index+tag.Length;
                bool end=tag.Groups[1].Value=="/";
                string name=tag.Groups[2].Value.ToLowerInvariant();
                if (skip!=null) { if (end && name==skip) skip=null; continue; }
                if (pre && name!="pre") continue;
                string Attr(string key)
                {
                    foreach (Match a in Attribute.Matches(tag.Groups[3].Value))
                        if (Words.CI.Equals(key,a.Groups[1].Value))
                            return WebUtility.HtmlDecode(a.Groups[2].Value+a.Groups[3].Value+a.Groups[4].Value);
                    return "";
                }
                string Url(string key)=>Attr(key).Replace(" ","%20").Replace("(","%28").Replace(")","%29");
                switch (name)
                {
                    case "script": case "style": if (!end) skip=name; break;
                    case "p": case "div": if (lists.Count==0 && !quote) Lines(2); break;
                    case "br": output.Append(quote?"  \n> ":"  \n"); break;
                    case "hr": Lines(2); output.Append("---"); Lines(2); break;
                    case "h1": case "h2": case "h3": case "h4": case "h5": case "h6":
                        Lines(2); if (!end) output.Append('#',name[1]-'0').Append(' '); break;
                    case "strong": case "b": output.Append("**"); break;
                    case "em": case "i": output.Append('*'); break;
                    case "del": case "s": case "strike": output.Append("~~"); break;
                    case "u": output.Append(end?"</u>":"<u>"); break;
                    case "pre": Lines(end?1:2); output.Append("```"); Lines(end?2:1); pre=!end; break;
                    case "code": output.Append('`'); break;
                    case "blockquote": Lines(2); quote=!end; if (quote) output.Append("> "); break;
                    case "a":
                        if (!end) { urls.Push(Url("href")); output.Append('['); }
                        else if (urls.Count>0) output.Append("](").Append(urls.Pop()).Append(')');
                        break;
                    case "img": output.Append("![").Append(Attr("alt")).Append("](").Append(Url("src")).Append(')'); break;
                    case "ul": case "ol":
                        Lines(lists.Count==0?2:1);
                        if (end) { if (lists.Count>0) lists.Pop(); if (lists.Count==0) Lines(2); }
                        else lists.Push(name=="ul"?0:int.TryParse(Attr("start"),out int start)?Math.Max(1,start):1);
                        break;
                    case "li":
                        Lines(1);
                        if (end) break;
                        output.Append(' ',Math.Min(16,Math.Max(0,lists.Count-1))*4);
                        if (lists.Count>0 && lists.Peek()!=0)
                        { int n=lists.Pop(); output.Append(n).Append(". "); lists.Push(n+1); }
                        else output.Append("- ");
                        break;
                    case "table": Lines(2); header=true; break;
                    case "tr":
                        if (!end) { Lines(1); output.Append('|'); columns=0; }
                        else if (header) { output.Append("\n|").Append(string.Concat(Enumerable.Repeat(" --- |",columns))); header=false; }
                        break;
                    case "th": case "td": output.Append(end?" |":" "); if (end) columns++; break;
                }
                if (output.Length>256*1024) throw new ArgumentException("Description too large.");
            }
            Content(source.Substring(offset));
            return output.ToString().Trim('\r','\n');
        }

        public static string Preview(string markdown)
        {
            // Never pass through arbitrary rich-text tags or load remote content.
            string safe=markdown.Replace("<","‹").Replace(">","›").Replace("\r","");
            try
            {
                var lines=safe.Split('\n');
                bool code=false;
                for (int i=0;i<lines.Length;i++)
                {
                    string line=lines[i];
                    if (line.StartsWith("```") || line.StartsWith("~~~")) { code=!code; lines[i]=""; continue; }
                    if (code) { lines[i]="    "+line; continue; }
                    line=Bullet.Replace(line,"$1•  ");
                    if (line.StartsWith("› ")) line="┃  "+line.Substring(2);
                    line=Link.Replace(line,m=>m.Groups[1].Length>0?"[Image · "+m.Groups[2].Value+"]":m.Groups[2].Value+" ↗");
                    line=Inline.Replace(line,m=>{
                        if (m.Groups[1].Success) return m.Groups[1].Value;
                        string mark=m.Groups[2].Value,text=m.Groups[3].Value;
                        return mark=="~~"?text:mark.Length==2?"<b>"+text+"</b>":"<i>"+text+"</i>";
                    });
                    lines[i]=Heading.Replace(line,m=>"<size="+(19-Math.Min(5,m.Groups[1].Length))+"><b>"+m.Groups[2].Value+"</b></size>");
                }
                return string.Join("\n",lines);
            }
            catch (RegexMatchTimeoutException) { return safe; }
        }
    }
}
