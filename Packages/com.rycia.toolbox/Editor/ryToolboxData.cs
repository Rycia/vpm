using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Rycia.Toolbox
{
    internal abstract class Record
    {
        public int schema = Store.Version;
        [JsonExtensionData] private Dictionary<string,JToken> Extra { get; set; }
        [JsonIgnore] public string file, revision;
    }

    internal sealed class Settings : Record
    {
        public string jinxxyProtected = "", gumroadProtected = "", itchProtected = "";
        public bool capitalizeTitles, ampersandTitles;
        public bool lookupPackageLinks=true, fillAfterImport=true;
        public List<Root> roots = new();
        public string categories = "", tags = "";
        public int refreshMinutes = 10, cardSize = 215, imageSize = 320;
        public bool list, sidebarRight;
        public bool blurAdult=true, blurWarnings=true;
        public List<AliasRule> creatorAliases=new();
        public List<AliasRule> tagAliases=TagMap.DefaultRules();
        public string Creator(string name)
        {
            foreach (var rule in creatorAliases)
                if (!string.IsNullOrWhiteSpace(rule.preferred) && (Words.CI.Equals(rule.preferred.Trim(),name) ||
                    Words.Split(rule.aliases).Contains(name,Words.CI))) return rule.preferred.Trim();
            return name;
        }
        public Limits limits = new();
        [JsonIgnore] public string[] Categories => Words.Split("Avatars, Worlds, Prefabs, Clothing & Accessories, Shaders, Materials & Textures, Animations, Tools, Audio, Particles & Effects, Systems, Source Files, Miscellaneous," + categories).Select(Words.Category).Distinct(Words.CI).ToArray();
        public void Validate()
        {
            if (roots.Any(r => r == null) || limits == null || creatorAliases.Any(r=>r==null)) throw new InvalidDataException();
            if (tagAliases==null || tagAliases.Any(r=>r==null)) throw new InvalidDataException();
            limits.Clamp();
            refreshMinutes = Math.Clamp(refreshMinutes, 0, 1440);
            cardSize = Math.Clamp(cardSize, 160, 360);
            imageSize = Math.Clamp(imageSize, 96, 512);
        }
    }

    internal sealed class Limits
    {
        public int archiveMB = 1024, expandedMB = 4096, entries = 120000, fileMB = 128,
            vertices = 400000, texture = 8192, objects = 32, memoryMB = 384, seconds = 30;
        public void Clamp()
        {
            archiveMB = Math.Clamp(archiveMB, 1, 8192);
            expandedMB = Math.Clamp(expandedMB, 1, 32768);
            entries = Math.Clamp(entries, 1, 300000);
            fileMB = Math.Clamp(fileMB, 1, 256);
            vertices = Math.Clamp(vertices, 3, 2000000);
            texture = Math.Clamp(texture, 128, 16384);
            objects = Math.Clamp(objects, 1, 128);
            memoryMB = Math.Clamp(memoryMB, 16, 2048);
            seconds = Math.Clamp(seconds, 1, 300);
        }
    }

    internal sealed class AliasRule
    {
        public string preferred="", aliases="";
        public void RenameTag(string name)
        {
            name=name.Trim();
            if (name.Length>0 && preferred.Trim().Length>0 && !Words.CI.Equals(name,preferred.Trim()))
                aliases=string.Join(", ",Words.Split(aliases).Append(preferred.Trim()).Where(a=>!Words.CI.Equals(a,name)).Distinct(Words.CI));
            preferred=name;
        }
    }

    // Compile a separate map per catalog. Rules are applied to indexed values only,
    // so changing a rule never rewrites source tags across the library.
    internal sealed class TagMap
    {
        public static List<AliasRule> DefaultRules()
        {
            var rules=new List<AliasRule>();
            void Add(string tag,params string[] aliases)=>rules.Add(new AliasRule {preferred=tag,aliases=string.Join(", ",aliases)});
            Add("Android","Quest","Meta Quest","Oculus Quest","Android / Quest","Quest / Android",
                "Android/Quest","Quest/Android","Android & Quest","Quest & Android");
            Add("PC","PCVR","PC VR");
            Add("iOS");
            Add("Cross-platform","Cross Platform","CrossPlatform");
            Add("PhysBones","PhysBone","Phys Bones","VRCPhysBone","VRCPhysBones");
            Add("Contacts","VRCContact","VRC Contacts","VRCContacts");
            Add("Constraints","Constraint");
            Add("Face Tracking","FaceTracking","Facial Tracking");
            Add("Full Body Tracking","Full-Body Tracking","FullBodyTracking","FBT");
            Add("Modular Avatar","ModularAvatar");
            Add("VRCFury","VRC Fury");
            Add("AudioLink","Audio Link");
            Add("FinalIK","Final IK");
            Add("Built-in Render Pipeline","Built-In RP","BiRP");
            Add("URP","Universal Render Pipeline");
            Add("HDRP","High Definition Render Pipeline");
            return rules;
        }
        static readonly string[] FixedKeys={"PC","Android","iOS","Cross-platform","Built-in Render Pipeline","URP","HDRP"};
        public static readonly TagMap Default=new(DefaultRules());
        readonly Dictionary<string,string> keys=new(Words.CI), names=new(Words.CI);
        public readonly List<string> conflicts=new();
        public string error {get;private set;}="";
        static string Clean(string value)=>Words.Label(value).Trim();
        readonly Dictionary<string,string> custom=new(Words.CI);
        public TagMap(IEnumerable<AliasRule> rules,string definitions="")
        {
            foreach (var tag in Words.Split(definitions))
            {
                var normalized=Words.CustomTag(tag);
                if (normalized.Length>0) custom[normalized]=tag;
            }
            foreach (var rule in rules)
            {
                string preferred=Clean(rule.preferred);
                if (preferred=="" || preferred.IndexOfAny(new[]{',','\r','\n'})>=0)
                { error="Enter one preferred tag for each rule or remove the empty rule."; continue; }
                var terms=Words.Split(rule.aliases).Prepend(preferred).Select(Clean).Distinct(Words.CI).ToList();
                if (terms.Any(t=>Filter.Warnings.Contains(t,Words.CI)))
                { error="Keep content warnings separate from tag aliases so their visibility controls always apply."; continue; }
                // The first matching rule owns a spelling. Never chain a later rule
                // through a preferred label already claimed as someone else's alias.
                if (keys.TryGetValue(preferred,out var owner) && !Words.CI.Equals(names[owner],preferred))
                { conflicts.Add(preferred); continue; }
                var available=terms.Where(t=>!keys.ContainsKey(t)).ToList();
                var fixedKeys=FixedKeys.Where(k=>available.Contains(k,Words.CI)).ToArray();
                if (fixedKeys.Length>1 || (owner!=null && fixedKeys.Length!=0))
                { error="Use separate rules for distinct platforms and render pipelines."; continue; }
                // A display rename must not change platform rank or rendering identity.
                string key=owner??fixedKeys.FirstOrDefault()??preferred;
                if (owner==null) names[key]=preferred;
                foreach (string term in terms)
                {
                    if (!keys.TryGetValue(term,out var existing)) keys[term]=key;
                    else if (!Words.CI.Equals(existing,key)) conflicts.Add(term);
                }
            }
        }
        public string Key(string text)
        {
            text=Clean(text);
            if (keys.TryGetValue(text,out var key)) return key;
            // Match older product spellings only for explicitly registered custom tags.
            if (custom.Count>0 && custom.TryGetValue(Words.CustomTag(text),out var name))
            {
                var label=Clean(name);
                if (!Filter.Warnings.Contains(label,Words.CI) && !keys.ContainsKey(label)) return label;
            }
            return text;
        }
        public IEnumerable<string> PreferredKeys=>names.Keys;
        public string Display(string key)=>Words.Caption(names.TryGetValue(key,out var name)?name:key);
        public IEnumerable<string> SearchAliases(HashSet<string> tags)=>
            keys.Where(pair=>pair.Key!=pair.Value && tags.Contains(pair.Value)).Select(pair=>pair.Key);
    }
    internal sealed class Root
    {
        public string name = "", path = "", category = "Miscellaneous", compatibility = "Unknown",
            tags = "", exclude = ".git,*.tmp,Thumbs.db";
        public bool enabled = true, recursive = true, inherit = true, tildeProducts;
    }

    internal sealed class Product : Record
    {
        public string id = Guid.NewGuid().ToString("N"), added = DateTime.UtcNow.ToString("yyyy-MM-dd");
        // A blank override follows discovery. A loose group or explicit selection owns only matching files.
        public string group = "", name = "", creators = "", description = "", category = "", compatibility = "",
            tags = "", suppressed = "", release = "", updated = "", version = "", notes = "", sources = "",
            license = "Auto", licenseType = "", terms = "", licenseNotes = "", licenseUrl = "",
            documentation = "", rankPC = "Unknown", rankAndroid = "Unknown", rankIOS = "Unknown",
            metrics = "", thumbnail = "", model = "", preferred = "", famId = "";
        public bool favorite, ignoreParent, requirementsReviewed, keepSeparate;
        public bool skipAutoLinks;
        public string sortTitle="", matchName="", licenseLabels="", commercialUse="", publicUploads="";
        public List<Credit> contributors=new();
        [JsonIgnore] public string MainCreator=>SplitCreators().FirstOrDefault()??"";
        public IEnumerable<string> SplitCreators()=>Words.Split(creators);
        public IEnumerable<string> Credits()=>SplitCreators().Concat(contributors.Select(c=>c.name)).Where(n=>!string.IsNullOrWhiteSpace(n)).Distinct(Words.CI);
        public List<string> merged = new(), locations = new(), selection = new(), hidden = new(), removedImages = new(), images = new(),
            ignoredKeys = new(), documents = new();
        public List<Tutorial> tutorials = new();
        public List<StoreFact> storeFacts = new();
        public Dictionary<string,string> storeBindings = new();
        public List<Link> links = new();
        public List<Purchase> purchases = new();
        public List<Key> keys = new();
        public List<Relation> relations = new();
        public List<Dependency> dependencies = new();
        public List<VersionRules> versionRules = new();
        public List<Variant> packages = new();
        // Only discovery-owned fields are refreshed by the scanner. Never store project state here.
        public List<FoundPackage> inventory = new();

        // A cover can be saved independently of the list of manually associated images.
        public IEnumerable<string> ImageReferences() => string.IsNullOrWhiteSpace(thumbnail) || Images.Icon(thumbnail)
            ? images : images.Append(thumbnail);

        public bool RemoveIcons()
        {
            bool changed=Images.Icon(thumbnail);
            if (changed) thumbnail="";
            foreach (var list in new[]{images,hidden,documents})
                changed|=list.RemoveAll(Images.Icon)>0;
            foreach (var fact in storeFacts.Where(f=>f.field=="Images" || f.field=="Thumbnail").ToArray())
            {
                var lines=fact.value.Split('\n');
                if (!lines.Any(Images.Icon)) continue;
                changed=true;
                fact.value=string.Join("\n",lines.Where(l=>!Images.Icon(l)));
                if (fact.value=="") storeFacts.Remove(fact);
            }
            return changed;
        }
        public void Validate()
        {
            if (!Guid.TryParse(id, out _) || new System.Collections.IList[] { merged, locations, selection, hidden, images,
                ignoredKeys, documents, contributors, tutorials, links, storeFacts, purchases, keys, relations, dependencies, packages, inventory }
                .Any(l => l == null || l.Cast<object>().Any(v => v == null)) ||
                purchases.Any(p=>p.attachments==null || p.attachments.Any(a=>a==null || !a.Valid())) ||
                storeBindings == null || storeFacts.Any(f => f.origins == null || f.origins.Contains(null)) ||
                versionRules==null || versionRules.Any(r=>r==null || r.removed==null || r.added==null || r.added.Contains(null)) ||
                packages.Any(v => v.dependencies == null || v.dependencies.Contains(null) || v.ignoredDetections==null)) throw new InvalidDataException();
            Titles.Unique(relations);
        }
    }

    internal sealed class Credit { public string name="", role=""; }
    internal sealed class Tutorial { public string title="", url="", subtitle=""; }
    internal sealed class Link { public string type = "Product", platform = "", url = "", jinxxyId = ""; }
    internal sealed class Purchase
    {
        public string platform = "", date = "", price = "", currency = "", reference = "";
        public bool gift;
        public string note="", tier="";
        public List<Receipt> attachments=new();
    }
    internal sealed class Receipt
    {
        public string id="", name="";
        [JsonIgnore] public string pending="";
        public bool Valid()=>Guid.TryParseExact(id,"N",out _) && !string.IsNullOrWhiteSpace(name) &&
            name!="." && name!=".." && name.IndexOfAny(Path.GetInvalidFileNameChars())<0 && name.TrimEnd(' ','.')==name;
        public string Location(string root=null)
        {
            if (!Valid()) throw new InvalidDataException();
            return Path.Combine(root??Store.Receipts,id,name);
        }
        public static Receipt Stage(string source)
        {
            if (!Words.Local(source) || !File.Exists(source) || (File.GetAttributes(source)&FileAttributes.ReparsePoint)!=0)
                throw new InvalidDataException();
            return new Receipt {id=Guid.NewGuid().ToString("N"),name=Path.GetFileName(source),pending=source};
        }

        // Copy only after the revision check. No source paths are serialized.
        public static void SavePending(Product product,string root,Action commit)
        {
            var added=product.purchases.SelectMany(p=>p.attachments).Where(a=>a.pending!="").ToList();
            var written=new List<string>();
            try
            {
                foreach (var file in added)
                {
                    string dest=file.Location(root);
                    var folder=Path.GetDirectoryName(dest);
                    if ((Directory.CreateDirectory(root).Attributes&FileAttributes.ReparsePoint)!=0 ||
                        Directory.Exists(folder) || (Directory.CreateDirectory(folder).Attributes&FileAttributes.ReparsePoint)!=0)
                        throw new IOException();
                    using var input=File.OpenRead(file.pending);
                    using var output=new FileStream(dest,FileMode.CreateNew,FileAccess.Write,FileShare.None);
                    written.Add(dest);
                    input.CopyTo(output);
                    output.Flush(true);
                }
                commit();
                foreach (var file in added) file.pending="";
            }
            catch
            {
                foreach (string path in written)
                    try { File.Delete(path); Directory.Delete(Path.GetDirectoryName(path),false); } catch (IOException) {} catch (UnauthorizedAccessException) {}
                throw;
            }
        }
    }
    internal sealed class Key { public string value = "", association = "", source = ""; }
    internal sealed class Relation { public string kind = "Compatible With", id = ""; }
    internal sealed class Dependency
    {
        public string name = "", id = "", package = "", range = "", alternatives = "", variants = "", url = "", notes = "";
        public bool optional;
        public bool unversionedAlternative;
    }
    internal sealed class FoundPackage
    {
        public string path, suggestedVersion, suggestedVariant;
        public long bytes, modifiedUtcTicks;
    }
    internal sealed class Variant
    {
        public bool nsfw, omitFromExport;
        public List<string> ignoredDetections=new();
        public string path = "", version = "", variant = "", date = "", avatar = "", platform = "", notes = "";
        public List<Dependency> dependencies = new();
    }

    internal static class Words
    {
        public const string Wearables="Clothing & Accessories";
        public static string CustomTag(string value)
        {
            string text=(value??"").Normalize(NormalizationForm.FormKC).ToLowerInvariant();
            var result=new StringBuilder();
            bool space=false;
            for (int i=0;i<text.Length;i++)
            {
                int start=i;
                var kind=System.Globalization.CharUnicodeInfo.GetUnicodeCategory(text,i);
                bool letter=char.IsLetterOrDigit(text,i);
                if (char.IsSurrogatePair(text,i)) i++;
                if (text[start] is '\'' or '’' or '‘' or 'ʼ' or '"' or '“' or '”') continue;
                if (letter)
                {
                    if (space && result.Length>0) result.Append(' ');
                    result.Append(text,start,i-start+1);
                    space=false;
                }
                else if (kind is System.Globalization.UnicodeCategory.NonSpacingMark or System.Globalization.UnicodeCategory.SpacingCombiningMark)
                {
                    if (!space && result.Length>0 && text[start]!='\ufe0f') result.Append(text,start,i-start+1);
                }
                else space=true;
            }
            return result.ToString();
        }
        public static string[] Definitions(string text,bool tags)=>Split((text??"").Replace('，',',').Replace('、',','))
            .Select(v=>tags?CustomTag(v):v).Where(v=>v.Length>0).Distinct(CI)
            .OrderBy(v=>v,StringComparer.CurrentCultureIgnoreCase).ToArray();

        public static string Label(string value)=>System.Text.RegularExpressions.Regex.Replace(value??"", @"\band\b","&",System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        public const string Surfaces="Materials & Textures";
        public static string Category(string category)
        {
            string label=Label(category).Trim();
            return label.ToLowerInvariant() switch {
                "clothing" or "accessories" or "clothing & accessories"=>Wearables,
                "materials" or "textures" or "materials & textures"=>Surfaces,
                "particles & effects"=>"Particles & Effects",
                "source files"=>"Source Files",
                _=>label
            };
        }
        // Keep stored keys and creator-supplied labels intact. Only format built-in UI text.
        public static string Caption(string key) => key switch {
            "Available from"=>"Available From", "Acquired from"=>"Acquired From", "Product type"=>"Product Type",
            "License type"=>"License Type", "Usage terms"=>"Usage Terms", "Commercial use"=>"Commercial Use",
            "Public uploads"=>"Public Uploads", "Custom license"=>"Custom License", "Fair use"=>"Fair Use",
            "Attribution required"=>"Attribution Required", "Redistribution allowed"=>"Redistribution Allowed",
            "Redistribution denied"=>"Redistribution Denied", "Modifications allowed"=>"Modifications Allowed",
            "Modifications denied"=>"Modifications Denied", "Commercial allowed"=>"Commercial Allowed",
            "Commercial denied"=>"Commercial Denied", "Public uploads allowed"=>"Public Uploads Allowed",
            "Public uploads denied"=>"Public Uploads Denied", "Cross-platform"=>"Cross-Platform",
            "Installed but modified"=>"Installed but Modified", "Partially installed"=>"Partially Installed",
            "Installation unknown"=>"Installation Unknown", "Performance unavailable"=>"Performance Unavailable",
            "Not In Project"=>"Not in Project", "Newest first"=>"Newest First", "Oldest first"=>"Oldest First",
            "Purchase date"=>"Purchase Date", "Recently viewed"=>"Recently Viewed",
            _=>SDK(key)
        };
        public static string SDK(string scope) => scope=="Avatars only" ? "Avatar SDK" : scope=="Worlds only" ? "World SDK" : scope;
        public static readonly StringComparer CI = StringComparer.OrdinalIgnoreCase;
        public static IEnumerable<string> Split(string value) => (value ?? "").Split(',', '\n').Select(s => s.Trim()).Where(s => s.Length > 0).Distinct(CI);
        public static string First(params string[] options) => options.FirstOrDefault(s => !string.IsNullOrWhiteSpace(s)) ?? "";
        public static string Full(string path) => Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar);
        public static bool Under(string path, string folder) => CI.Equals(path,folder) || path.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
        public static string Relative(string dir, string file) => Under(file,dir) && file.Length > dir.Length ? file.Substring(dir.Length+1) : file;
        public static bool Local(string path) => !string.IsNullOrEmpty(path) && path.Length >= 3 &&
            char.IsLetter(path[0]) && path[1] == ':' && (path[2] == '\\' || path[2] == '/') && !path.Substring(2).Contains(':');
        public static string Resolve(string dir, string relative)
        {
            if (string.IsNullOrWhiteSpace(relative)) return "";
            try
            {
                if (Local(relative)) return Path.GetFullPath(relative);
                var full = Path.GetFullPath(Path.Combine(dir, relative));
                return Under(full, dir) ? full : "";
            }
            catch { return ""; }
        }
    }

    internal static class Store
    {
        public const int Version = 2;
        // Keep personal data outside the package and every Unity project.
        public static string ProfileDirectory=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Rycia","Toolbox");
        public static string ResolveConfig(string profile)
        {
            var pointer=Path.Combine(profile,"config-path.txt");
            if (!File.Exists(pointer)) return Path.Combine(profile,"Rycia.Toolbox.config.json");
            string target=Read(pointer,4096).Trim();
            if (!Words.Local(target) || !target.EndsWith(".config.json",StringComparison.OrdinalIgnoreCase) || !File.Exists(target))
                throw new InvalidDataException("The selected Toolbox settings file is unavailable.");
            return Path.GetFullPath(target);
        }
        static string config;
        public static string Config=>config??=ResolveConfig(ProfileDirectory);
        static string DataPrefix=>Config.Substring(0,Config.Length-".config.json".Length);
        public static string Receipts=>DataPrefix+".Purchases";
        public static string Cache=>DataPrefix+".Cache";
        private static readonly JsonSerializerSettings Options = new()
        {
            MaxDepth = 32, TypeNameHandling = TypeNameHandling.None, MetadataPropertyHandling = MetadataPropertyHandling.Ignore,
            DateParseHandling = DateParseHandling.None, NullValueHandling = NullValueHandling.Ignore,
            ObjectCreationHandling = ObjectCreationHandling.Replace
        };
        public static string Json(object value) => JsonConvert.SerializeObject(value, Formatting.Indented, Options);
        public static T Parse<T>(string value) => JsonConvert.DeserializeObject<T>(value, Options);
        public static T Copy<T>(T value) where T : Record
        {
            var result = Parse<T>(Json(value));
            result.file = value.file;
            result.revision = value.revision;
            return result;
        }
        public static string Hex(byte[] bytes) => BitConverter.ToString(bytes).Replace("-", "").ToLowerInvariant();
        public static string Hash(string data)
        {
            using var sha = SHA256.Create();
            return Hex(sha.ComputeHash(Encoding.UTF8.GetBytes(data)));
        }
        public static string Read(string path, int max = 8 << 20)
        {
            using var input = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            if (input.Length > max) throw new InvalidDataException();
            using var reader = new StreamReader(input, new UTF8Encoding(false,true));
            return reader.ReadToEnd();
        }
        public static T Load<T>(string file) where T : Record
        {
            var raw = Read(file);
            var doc = Parse<JObject>(raw) ?? throw new InvalidDataException();
            if (doc.Descendants().Any(t=>t.Type==JTokenType.Null)) throw new InvalidDataException();
            int schema = (int?)doc["schema"] ?? 1;
            if (schema < 1 || schema > Version) throw new InvalidDataException();
            if (schema == 1)
            {
                if (doc["creator"] != null && doc["creators"] == null) doc["creators"] = doc["creator"];
                doc["schema"] = Version;
            }
            if (typeof(T) == typeof(Product) && (string.IsNullOrWhiteSpace((string)doc["id"]) || string.IsNullOrWhiteSpace((string)doc["name"]))) throw new InvalidDataException();
            var result = doc.ToObject<T>(JsonSerializer.Create(Options));
            if (result is Product product) product.Validate();
            if (result is Settings settings) settings.Validate();
            result.revision = Hash(raw);
            result.file = file;
            return result;
        }
        public static Settings Configuration() => File.Exists(Config) ? Load<Settings>(Config) : new Settings { file = Config };

        public static void Save(Record record)
        {
            if (record is Product product) product.Validate();
            if (record is Settings settings)
            {
                if ((settings.jinxxyProtected != "" || settings.gumroadProtected != "" || settings.itchProtected != "") && record.file != Config) throw new InvalidDataException();
                settings.Validate();
                Directory.CreateDirectory(Path.GetDirectoryName(record.file));
            }
            var text = Json(record);
            if (Encoding.UTF8.GetByteCount(text) > (8 << 20)) throw new InvalidDataException();
            // Serialize competing editors, then compare against the exact revision the user edited.
            using var mutex = new System.Threading.Mutex(false, @"Local\RyciaToolbox" + Hash(record.file.ToUpperInvariant()));
            try { if (!mutex.WaitOne(800)) throw new IOException(); }
            catch (System.Threading.AbandonedMutexException) { }
            try
            {
                string current = File.Exists(record.file) ? Hash(Read(record.file)) : null;
                if (current != record.revision) throw new Conflict();
                void Commit()=>Atomic(record.file, Encoding.UTF8.GetBytes(text), current != null);
                if (record is Product entry) Receipt.SavePending(entry,Receipts,Commit);
                else Commit();
                record.revision = Hash(text);
            }
            finally { mutex.ReleaseMutex(); }
        }
        public sealed class Conflict : IOException { }
        public static void Atomic(string file, byte[] bytes, bool replace)
        {
            string temp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var output = new FileStream(temp,FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    output.Write(bytes,0,bytes.Length);
                    output.Flush(true);
                }
                if (replace) File.Replace(temp,file,null);
                else File.Move(temp,file);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }

        public static string Cached(string group, string key) => Path.Combine(Cache,group,Hash(key) + ".rycache");
        public static void CacheBytes(string path, byte[] bytes)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                Atomic(path,bytes,File.Exists(path));
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        public static void Clear(params string[] groups)
        {
            foreach (var group in groups)
            {
                string folder = Path.Combine(Cache,group);
                if (!Directory.Exists(folder) || (File.GetAttributes(folder) & FileAttributes.ReparsePoint) != 0) continue;
                foreach (string file in Directory.EnumerateFiles(folder, "*.rycache"))
                    if (System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(file), @"^[a-f0-9]{64}\.rycache$")) File.Delete(file);
            }
        }
    }
}
