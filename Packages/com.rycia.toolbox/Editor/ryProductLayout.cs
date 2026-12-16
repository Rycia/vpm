using System;
using System.Collections.Generic;

namespace Rycia.Toolbox
{
    // Integrate wheel distance, not frames. Reverse immediately and never bank
    // movement against an edge after filtering or resizing.
    internal sealed class WheelScroll
    {
        float target;
        double last;
        public bool Active { get; private set; }
        public void Stop()=>Active=false;
        public void Push(float current,float delta,float limit,double now)
        {
            if (!Active || (target-current)*delta<=0) { target=current; last=now; }
            target=Math.Clamp(target+delta*20,0,Math.Max(0,limit));
            Active=target!=current;
        }
        public float Advance(float current,float limit,double now)
        {
            if (!Active) return current;
            target=Math.Clamp(target,0,Math.Max(0,limit));
            float offset=(float)((current-target)*Math.Exp(-Math.Max(0,now-last)*27));
            last=now;
            if (Math.Abs(offset)<.25f) { Stop(); return target; }
            return target+offset;
        }
    }

    internal static class ProductLayout
    {
        // Plan before drawing so Layout and Repaint reserve the same number of rows.
        public static List<(float x,int line,float width)> Tags(float[] widths,float available,bool expanded,out bool overflow,bool showToggle=true)
        {
            var positions=new List<(float,int,float)>();
            void Pack(bool reserve)
            {
                positions.Clear();
                int row=0;
                float x=0;
                float Limit()=>available-(reserve && row==1?100:0);
                foreach (float width in widths)
                {
                    if (x>0 && x+width>Limit()) { row++; x=0; }
                    if (reserve && !expanded && row>1) break;
                    float size=Math.Min(Limit(),width);
                    positions.Add((x,row,size));
                    x+=size+5;
                }
            }
            Pack(false);
            overflow=positions.Count>0 && positions[positions.Count-1].Item2>1;
            if (overflow && showToggle) Pack(true);
            return positions;
        }

        public static string Relationship(string kind,bool incoming)=>kind switch {
            "Compatible With"=>incoming?"For this asset":"Compatible with",
            "Remaster Of"=>incoming?"Remasters":"Remaster of",
            "Material or Texture For"=>incoming?"Materials & textures for this asset":"Material or texture for",
            "Edit For"=>incoming?"Edits for this asset":"Edit for",
            "Parent"=>incoming?"For this asset":"Parent product",
            "Included With"=>incoming?"Included in this asset":"Included with",
            "Alternative To"=>"Alternatives",
            "Recommended With"=>"Recommended together",
            _=>"Related products"
        };
    }
}
