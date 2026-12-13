using System;
using System.Collections.Generic;

namespace Rycia.Toolbox
{
    internal static class ProductLayout
    {
        // Plan before drawing so Layout and Repaint reserve the same number of rows.
        public static List<(float x,int line,float width)> Tags(float[] widths,float available,bool expanded,out bool overflow)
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
            if (overflow) Pack(true);
            return positions;
        }

        public static string Relationship(string kind,bool incoming)=>kind switch {
            "Compatible With"=>incoming?"For this asset":"Compatible with",
            "Add-on For"=>incoming?"For this asset":"Add-on for",
            "Edit For"=>incoming?"Edits for this asset":"Edit for",
            "Parent"=>incoming?"For this asset":"Parent product",
            "Included With"=>incoming?"Included in this asset":"Included with",
            "Alternative To"=>"Alternatives",
            "Recommended With"=>"Recommended together",
            _=>"Related products"
        };
    }
}
