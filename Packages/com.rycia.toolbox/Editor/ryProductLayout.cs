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
        public static string StoreExample(string field)=>field switch
        {
            "Variants"=>"Options listed on the store page",
            "Price"=>"Listed price and currency",
            "Version"=>"Version shown on the store page",
            "Description"=>"Paste the store description…",
            _=>Example(field)
        };

        public static string Example(string label)=>label switch
        {
            "Title"=>"Product title",
            "Sort Title"=>"Automatic from title",
            "Version"=>"1.2.0",
            "Manual tags"=>"AudioLink, PhysBones",
            "Suppress tags"=>"Tags to hide, separated by commas",
            "Released" or "Updated" or "Added" or "Purchased" or "Release date"=>"YYYY-MM-DD",
            "Performance metrics"=>"Triangle count, texture memory, draw calls…",
            "Documentation"=>"Setup instructions or usage tips…",
            "Private notes"=>"Personal reminders about this product…",
            "Terms URL"=>"https://example.com/license",
            "Recorded terms"=>"Paste the original license terms…",
            "Your licensing notes"=>"Permissions, restrictions or questions to follow up…",
            "Custom license"=>"License name and version",
            "Variant or purchase"=>"Variant name or order reference",
            "Acquired from"=>"BOOTH, Jinxxy or another source",
            "Purchase note"=>"Gift details or commission context…",
            "Price"=>"12.50",
            "Currency"=>"USD",
            "Reference"=>"Order or receipt number",
            "Package ID"=>"com.vrcfury.vrcfury",
            "Version range"=>">=1.5 <2",
            "Display name"=>"Dependency name",
            "OR alternatives"=>"Alternative IDs, separated by commas",
            "Variants"=>"All variants",
            "Source URL"=>"https://example.com/download",
            "Installation notes"=>"Required steps or import order…",
            "Image URL"=>"https://example.com/cover.png",
            "Video"=>"YouTube link, video URL or file path",
            "Subtitle file"=>"Path to an .srt or .vtt file",
            "New product name"=>"Name for the selected packages",
            "Variant"=>"Lite, Full or another edition",
            "Avatar"=>"Compatible base name",
            "Package notes"=>"Setup notes for this package…",
            "Matching title"=>"Use product title",
            "Store names"=>"BOOTH, Jinxxy",
            "URL"=>"https://example.com/",
            "Platform"=>"Store name",
            "Label"=>"Link label",
            "Jinxxy product ID"=>"Numeric ID from your creator dashboard",
            "Folder"=>@"D:\Library\Avatars",
            "Default tags"=>"PC, Paid",
            "Exclude"=>"*.tmp, Backup*, Sources/*.png",
            "Preferred name"=>"Creator name to display",
            "Aliases"=>"Other spellings, separated by commas",
            "Name"=>"Store listing title",
            "Creator"=>"Store creator name",
            "Tags"=>"Store tags, separated by commas",
            "Category"=>"Store category",
            "Platforms"=>"PC, Android",
            "Summary"=>"Short product summary…",
            "Requirements"=>"Required packages or setup instructions…",
            "Terms"=>"Paste the original usage terms…",
            "Contributors"=>"Contributors credited on the listing",
            "Purchase pages"=>"Direct product URLs",
            _=>"Enter "+label.ToLowerInvariant()+"…"
        };

        // Format only the displayed text. Empty keys still mean unset or inherited.
        public static string OptionLabel(string text,string fallback=null) =>
            Words.First(text,fallback,"Unknown").Replace("&","＆").Replace("/","∕");

        // Reserve room for the scrollbar and the inset around the product.
        public static (float gallery,float details) Columns(float width,bool media)
        {
            float inner=Math.Max(240,width-56);
            if (width<760) return (media?inner:0,inner);
            float gallery=media?Math.Clamp((float)Math.Floor(inner*.36f),254,480):82;
            return (gallery,inner-gallery-24);
        }

        public static bool ShowSummary(float width,float title,float summary)=>
            summary>0 && title+summary+18<=width;

        // Keep bookkeeping tags in the expanded list and in search, out of the overview.
        public static bool OverviewTag(string tag,Listing item)=>
            !Words.CI.Equals(tag,item.main.Category) && !Words.CI.Equals(tag,item.main.Compatibility)
            && !Words.CI.Equals(tag,item.status) && !Words.CI.Equals(tag,item.dependency)
            && !Words.CI.Equals(tag,item.license) &&
            tag is not ("Favorites" or "In Project" or "Not In Project" or "Recently Added"
                or "Installed Version Unknown" or "Platform Unknown" or "Performance unavailable"
                or "Rendering Compatibility Unknown" or "Unknown Source" or "Update Available");

        // Plan before drawing so Layout and Repaint reserve the same number of rows.
        public static List<(float x,int line,float width)> Tags(float[] widths,float available,bool expanded,out bool overflow,bool showToggle=true,bool reserveToggle=false)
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
            if (showToggle && (overflow || reserveToggle)) Pack(true);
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
