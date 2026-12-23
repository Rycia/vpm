using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;
using System.Collections.Generic;

namespace Rycia.Toolbox
{
    internal static class ToolboxChecks
    {
        static void Expect(bool value,string message)
        {
            if (!value) throw new Exception(message);
            Console.WriteLine("PASS  "+message);
        }
        static void Tar(string path,string entry) => TarFiles(path,(entry,"v 0 0 0\nv 1 0 0\nv 0 1 0\nf 1 2 3\n",""));
        static void TarFiles(string path,params (string path,string text,string id)[] files)
        {
            using var output=new GZipStream(File.Create(path),CompressionMode.Compress);
            void Put(string name,string content)
            {
                byte[] h=new byte[512],b=Encoding.UTF8.GetBytes(content);
                Encoding.ASCII.GetBytes(name).CopyTo(h,0);
                Encoding.ASCII.GetBytes(Convert.ToString(b.Length,8)).CopyTo(h,124);
                for (int i=148;i<156;i++) h[i]=32;
                h[156]=48;
                Encoding.ASCII.GetBytes(Convert.ToString(h.Sum(x=>(int)x),8)).CopyTo(h,148);
                output.Write(h,0,h.Length);
                output.Write(b,0,b.Length);
                int padding=(512-b.Length%512)%512;
                output.Write(new byte[padding],0,padding);
            }
            foreach (var file in files)
            {
                string id=file.id==""?Guid.NewGuid().ToString("N"):file.id;
                Put(id+"/asset",file.text);
                Put(id+"/pathname",file.path);
            }
            output.Write(new byte[1024],0,1024);
        }
        static void CheckDetection(string dir)
        {
            const string pro="57f087a000b2c1687ba083ae4f8854de",toon="e9f30272e2d12c945851329f504df73d";
            const string lil="df12117ecd77c31469c224178886498e",mochie="1109e9bdc6f65cb44abfa6b4981829dc";
            const string final="bfac4fa329d1f4f23814af71a247c14b",ma="2df373bf91cf30b4bbd495e11cb1a2ec";
            const string fury="d9e94e501a2d4c95bff3d5601013d923",optimizer="15e0f77126a8696498bf16d06aa7991b";
            string Mat(string id)=>"%YAML 1.1\nMaterial:\n  m_Shader: {fileID: 4800000, guid: "+id+", type: 3}\n";
            string Script(string id)=>"  m_Script: {fileID: 11500000, guid: "+id+", type: 3}\r\n";
            string path=Path.Combine(dir,"Test.unitypackage"),cache=Path.Combine(dir,"detections");
            var part=new Part {category="Prefabs",data=new Product {name="Testing",file=Path.Combine(dir,"unit.assetinfo")}};
            var v=new Variant {path="Test.unitypackage",version="1"};
            var p=new Package {owner=part,info=v,path=path};
            part.packages.Add(p);
            var scan=new Scan(); scan.parts.Add(part);
            var cat=new Catalog();
            void Read()
            {
                var file=new FileInfo(path);
                p.stamp=file.LastWriteTimeUtc.Ticks; p.size=file.Length;
                p.inspection=Archive.Inspect(p,new Limits(),default,true,cache);
                cat.Build(scan);
            }
            // The script field crosses a 64 KiB buffer boundary beyond the ordinary GUID sample.
            string large=new string(' ',5*65536-19)+"\n"+Script(ma)+Script(fury)+Script(final)+Script(optimizer);
            TarFiles(path,("Assets/Avatar.prefab",large,""),("Assets/Body.mat",Mat(pro),""),
                ("Assets/Face.mat",Mat(toon),""),("Assets/Hair.mat",Mat(lil),""),("Assets/Glass.mat",Mat(mochie),""));
            Read();
            Expect(p.inspection.detected.Count==8 && p.requirements.dependencies.Count==7 &&
                p.requirements.dependencies.All(d=>cat.Check(d)=="Missing") && cat.items.Single().dependency=="Dependencies Missing",
                "Detect eight shader and prefab families without installations and combine Poiyomi editions");
            Expect(Archive.Inspect(p,new Limits(),default,false,cache).detected[KnownAssets.MA]=="Assets/Avatar.prefab",
                "Stream split late component references and preserve archive evidence in cache");
            foreach (string key in new[]{KnownAssets.Toon,KnownAssets.Stub,KnownAssets.Lil,KnownAssets.Mochie,KnownAssets.MA,KnownAssets.Fury,KnownAssets.D4rk})
                cat.registry[key]="1.0";
            cat.Build(scan);
            Expect(cat.items.Single().dependency=="Dependencies Met" && cat.Check(new Dependency {name="FinalIK"})=="Satisfied",
                "Toon and FinalIK Stub fulfill Pro and FinalIK including named exporter entries");
            cat.registry.Clear();
            cat.legacyAssets.Add(KnownAssets.Pro); cat.legacyAssets.Add(KnownAssets.Final);
            Expect(cat.Check(new Dependency {package=KnownAssets.Toon})=="Satisfied" &&
                cat.Check(new Dependency {package=KnownAssets.Stub})=="Satisfied","Legacy Pro and FinalIK assets satisfy the reverse alternatives");
            part.category="Shaders"; cat.Build(scan);
            Expect(p.requirements.dependencies.Count==4,"Shader category skips material dependencies and preserves components");
            part.category="Prefabs";
            TarFiles(path,("Assets/Toon.mat",Mat(toon),""),("Assets/Notes.txt",Script(final)+" VRCFury",""),
                ("Assets/Noise.prefab","  m_AnyOtherField: {guid: "+ma+"}\n",""));
            Read();
            Expect(p.requirements.dependencies.Single().package==KnownAssets.Toon,"Toon stays distinct and unrelated fields and notes create no requirements");
            v.ignoredDetections.Add(KnownAssets.Toon); cat.Build(scan);
            Expect(p.requirements.dependencies.Count==0,"Archive-specific suppression survives catalog rebuild");
            v.ignoredDetections.Clear();
            v.dependencies.Add(new Dependency {package=KnownAssets.Pro,range=">=9.0"}); cat.Build(scan);
            Expect(p.requirements.dependencies.Single().range==">=9.0","Explicit requirements retain version constraints without duplicate shader rows");
            v.dependencies.Clear();
            TarFiles(path,("Assets/Shader.shader","Shader",lil),("Assets/Sample.mat",Mat(mochie),""),
                ("Assets/Demo.prefab",Script(final),""),("Assets/VRIK.cs","script",final));
            Read();
            Expect(p.requirements.dependencies.Count==0,"Shader distributions and bundled scripts avoid self-dependencies");
            string optimized=Guid.NewGuid().ToString("N");
            TarFiles(path,("Assets/OptimizedShaders/Effect/Poiyomi.shader","Shader",optimized),
                ("Assets/Effect.mat",Mat(optimized)+"    OriginalShader: .poiyomi/Poiyomi 8.0/Poiyomi Toon\n",""));
            Read();
            Expect(p.requirements.dependencies.Single().package==KnownAssets.Toon && p.inspection.optimized.Contains(KnownAssets.Toon),
                "Optimized material retains its original shader family");
        }
        sealed class ImageStub : System.Net.Http.HttpMessageHandler
        {
            readonly byte[] data;
            public ImageStub(byte[] bytes) { data=bytes; }
            protected override System.Threading.Tasks.Task<System.Net.Http.HttpResponseMessage> SendAsync(System.Net.Http.HttpRequestMessage request,CancellationToken token)
            {
                if (request.RequestUri.Scheme!="https" || request.Headers.Authorization!=null || request.Headers.Contains("x-api-key")) throw new Exception();
                return System.Threading.Tasks.Task.FromResult(new System.Net.Http.HttpResponseMessage(System.Net.HttpStatusCode.OK)
                    {Content=new System.Net.Http.ByteArrayContent(data)});
            }
        }
        sealed class StoreStub : System.Net.Http.HttpMessageHandler
        {
            public Func<System.Net.Http.HttpRequestMessage,string> send;
            protected override System.Threading.Tasks.Task<System.Net.Http.HttpResponseMessage> SendAsync(System.Net.Http.HttpRequestMessage request,CancellationToken token)
            {
                var body=send(request);
                return System.Threading.Tasks.Task.FromResult(new System.Net.Http.HttpResponseMessage(body==null?System.Net.HttpStatusCode.Forbidden:System.Net.HttpStatusCode.OK)
                { Content=new System.Net.Http.StringContent(body??"") });
            }
        }
        static void CheckStores(string dir)
        {
            var arena=StoreLink.Read(new Link {url="vrcarena.com/assets/b211b-novabeast-vrchat-avatar"});
            Expect(arena.platform=="VRCArena" && arena.url.StartsWith("https://www.vrcarena.com/assets/") &&
                StoreLink.Read(new Link {url="vrcarena.com/authors/123"})==null,"VRCArena accepts exact asset references only");
            void Zip(string name,string path)
            {
                using var stream=File.Create(Path.Combine(dir,name+".zip"));
                using var zip=new System.IO.Compression.ZipArchive(stream,System.IO.Compression.ZipArchiveMode.Create);
                using var writer=new StreamWriter(zip.CreateEntry(path).Open());
                writer.Write("test");
            }
            Zip("Pack","sub/item.unitypackage");
            var sample=ToolboxZip.Inspect(new FileInfo(Path.Combine(dir,"Pack.zip")));
            sample.Extract(CancellationToken.None);
            Expect(!File.Exists(sample.path) && File.ReadAllText(Path.Combine(sample.Target,"sub/item.unitypackage"))=="test","ZIP verified before removal");
            Zip("BadChecksum","lost.unitypackage");
            string corrupted=Path.Combine(dir,"BadChecksum.zip");
            var encoded=File.ReadAllBytes(corrupted);
            for (int offset=0;offset<encoded.Length-20;offset++)
                if (BitConverter.ToUInt32(encoded,offset)==0x02014b50) { encoded[offset+16]^=1; break; }
            File.WriteAllBytes(corrupted,encoded);
            var mismatched=ToolboxZip.Inspect(new FileInfo(corrupted));
            try { mismatched.Extract(CancellationToken.None); } catch (InvalidDataException) {}
            Expect(File.Exists(corrupted) && !Directory.Exists(mismatched.Target),"ZIP with corrupt CRC keeps original without publishing partial files");
            Zip("Slip","../escape.unitypackage");
            var bad=ToolboxZip.Inspect(new FileInfo(Path.Combine(dir,"Slip.zip")));
            try { bad.Extract(CancellationToken.None); } catch (InvalidDataException) {}
            Expect(File.Exists(bad.path) && !Directory.Exists(bad.Target) && !File.Exists(Path.Combine(dir,"escape.unitypackage")),"ZIP rejects traversal and retains source");
            Zip("Pack","new.unitypackage");
            sample=ToolboxZip.Inspect(new FileInfo(sample.path));
            try { sample.Extract(CancellationToken.None); } catch (IOException) {}
            Expect(File.Exists(sample.path) && !File.Exists(Path.Combine(sample.Target,"new.unitypackage")),"ZIP refuses existing destination");
            var j=StoreLink.Read(new Link {url="https://jinxxy.com/Example/Coat?tracking=123"});
            var g=StoreLink.Read(new Link {url="https://example.gumroad.com/l/coat"});
            var b=StoreLink.Read(new Link {url="https://shop.booth.pm/en/items/6712229#more"});
            Expect(j.url=="https://jinxxy.com/Example/Coat" && b.slug=="6712229" && g.shop=="example","Normalize supported store links and drop tracking data");
            var linked=new Product {creators="Rycia",name="Sombre"};
            Expect(StoreLink.AddProducts(linked,"jinxxy.com/Rycia/sombre rycia-soulblight.net/shop/sombre/") &&
                StoreLink.AddProducts(linked,"[\"https://jinxxy.com/Rycia/sombre\",\"http://rycia-soulblight.net/shop/sombre/\"]") &&
                linked.links.Count==2 && RyciaShop.Sources(linked).Length==2 &&
                linked.links.All(l=>l.url.StartsWith("https://")),"Bulk store links accept bare domains and JSON arrays, upgrade HTTP and deduplicate");
            Expect(RyciaShop.LicenseName(linked)==RyciaShop.License && RyciaShop.LicenseTerms(linked)==RyciaShop.Terms,
                "Shop listing defaults to Rycia's License and latest terms");
            linked.licenseType="MIT";
            Expect(RyciaShop.LicenseName(linked)=="MIT" && RyciaShop.LicenseTerms(linked)=="","Explicit license wins");
            Expect(new[]{"https://jinxxy.com.bad.test/S/P","https://gumroad.com@bad.test/l/s","ftp://shop.booth.pm/items/1","https://shop.gumroad.com:8443/l/p","https://booth.pm/items/1%2f2"}
                .All(u=>StoreLink.Read(new Link {url=u})==null) && StoreLink.Read(new Link {url=j.url,type="Other"})==null,"Reject unsupported URLs, ports and non-product links");
            string secret=Guid.NewGuid().ToString("N");
            var prefs=Store.Parse<Settings>("{\"googleProtected\":\"retired\",\"autoTranslate\":true}");
            Expect(!prefs.translateDescriptions && !Store.Json(prefs).Contains("retired"),"MyMemory requires opt-in and drops retired keys");
            string email="person+toolbox@example.org";
            prefs.translationEmailProtected=StoreCredentials.Seal(email);
            Expect(!Store.Json(prefs).Contains(email) && StoreCredentials.Open(Store.Copy(prefs).translationEmailProtected)==email,"MyMemory email encrypted");
            Expect(MyMemory.ValidEmail(email) && !MyMemory.ValidEmail("bad address") && MyMemory.Limit(true)==50000 && MyMemory.Limit(false)==5000,"MyMemory email validation and character tiers");
            var unicodeSample=string.Concat(Enumerable.Repeat("こんにちは。👋 Bonjour\n",90));
            var chunks=MyMemory.Segments(unicodeSample).ToArray();
            Expect(chunks.Length>1 && string.Concat(chunks)==unicodeSample && chunks.All(c=>Encoding.UTF8.GetByteCount(c)<=500 && !char.IsHighSurrogate(c.Last())),"MyMemory Unicode segments");
            string folder=Path.Combine(dir,"translations");
            int sent=0;
            MyMemory.Result Translate(string q,string lang="en",string address="")=>
                MyMemory.Translate(folder,address,q,lang,CancellationToken.None,new StoreStub{send=req=>{
                    sent++;
                    var uri=req.RequestUri;
                    if (uri.Host!="api.mymemory.translated.net" || uri.AbsolutePath!="/get" || req.Method.Method!="GET" ||
                        !uri.Query.Contains("autodetect%7C"+lang) || uri.Query.Contains("&de=")!=(address!="") ||
                        (address!="" && !uri.Query.Contains(Uri.EscapeDataString(email)))) throw new Exception();
                    if (q=="pause") return "{\"responseStatus\":429,\"quotaFinished\":true}";
                    if (q=="same") return "{\"responseStatus\":\"403\",\"responseDetails\":\"PLEASE SELECT TWO DISTINCT LANGUAGES\"}";
                    return "{\"responseStatus\":200,\"responseData\":{\"translatedText\":\"Hello\"}}";
                }});
            Expect(Translate("こんにちは").text=="Hello" && Translate("こんにちは").text=="Hello" && sent==1,"MyMemory disk cache avoids a second request");
            Expect(Translate("こんにちは","de").text=="Hello" && Translate("さようなら").text=="Hello" && sent==3,"MyMemory target and text invalidate cache");
            Expect(Translate("same").text=="same" && Translate("same").text=="same" && sent==4,"MyMemory same language preserves source");
            Expect(Translate("pause").retry>DateTime.UtcNow && Translate("blocked").text==null && sent==5 && Translate("こんにちは").text=="Hello","MyMemory quota pauses requests but permits cache hits");
            Expect(Translate("blocked","en",prefs.translationEmailProtected).text=="Hello" && sent==6,"MyMemory email tier sends encoded email only when enabled");
            if (Environment.GetEnvironmentVariable("TOOLBOX_TRANSLATION_SMOKE")=="1")
            {
                var live=MyMemory.Translate(Path.Combine(dir,"live-translation"),"","これはアバター用の衣装です。","en",CancellationToken.None);
                Expect(!string.IsNullOrWhiteSpace(live.text) && live.text.Contains("avatar"),"MyMemory live Japanese translation");
            }
            var config=new Settings { jinxxyProtected=StoreCredentials.Seal(secret),gumroadProtected=StoreCredentials.Seal(secret+"g"),itchProtected=StoreCredentials.Seal(secret+"i") };
            Expect(!Store.Json(config).Contains(secret) && StoreCredentials.Open(Store.Copy(config).jinxxyProtected)==secret,"Windows user encryption survives config serialization");
            config.file=Path.Combine(dir,"alternate.json");
            bool rejected=false;
            try { Store.Save(config); } catch (InvalidDataException) { rejected=true; }
            Expect(rejected && !File.Exists(config.file),"Credential settings cannot be saved to arbitrary paths");
            var stub=new StoreStub();
            using var client=new StoreClient(config,stub);
            StoreResult Fetch(StoreLink link)=>client.Fetch(link,CancellationToken.None).GetAwaiter().GetResult();
            var itch=StoreLink.Read(new Link{url="Example.itch.io/coat?ref=not-sent"});
            var neff=StoreLink.Read(new Link{url="artbyneffertity.com/store/example/?via=ref"});
            Expect(itch.platform=="itch.io" && neff.platform=="Neffertity" &&
                StoreLink.Read(new Link{url="www.artbyneffertity.com/account/login"})==null,"Only recognized store product paths");
            stub.send=req=>req.RequestUri.AbsoluteUri=="https://api.itch.io/profile/games" &&
                req.Headers.Authorization?.ToString()=="Bearer "+secret+"i" && !req.Headers.Contains("x-api-key")?
                "{games:[{id:11,title:'Wrong seller',url:'https://other.itch.io/coat'},{id:12,title:'Coat',url:'https://example.itch.io/coat',short_text:'summary',published_at:'2020-04-05T10:00:00Z',cover_url:'https://img.itch.zone/a.jpg'}]}":null;
            var fetched=Fetch(itch);
            Expect(fetched.values["Name"]=="Coat" && fetched.values["Released"]=="2020-04-05" &&
                GalleryIndex.MediaUrls(itch.platform,fetched).Single()=="https://img.itch.zone/a.jpg","itch.io limits creator credentials to API and matches full URL");
            stub.send=req=>req.RequestUri.PathAndQuery switch {
                "/profile/owned-keys?per_page=100&page=1"=>"{owned_keys:[{id:77,game:{id:17,title:'Hat',url:'https://maker.itch.io/hat',license:'CC0',min_price:455}}]}",
                "/games/17/uploads?download_key_id=77"=>"{uploads:[{id:6,filename:'hat.zip',size:123}]}",
                _=>null
            };
            var owned=Fetch(StoreLink.Read(new Link {url="maker.itch.io/hat"}));
            Expect(owned.access.StartsWith("Owned") && owned.values["Terms"]=="CC0" && owned.values["Price"]=="4.55 USD" &&
                owned.downloads.Single().Local(Array.Empty<string>())=="Missing by name" &&
                !Store.Json(owned.values).Contains("77") && !StoreClient.ItchCdn(new Uri("https://itch.zone.bad.test/")),"itch.io matches owned game and keeps key IDs private");
            var upload=owned.downloads.Single();
            string savePath=Path.Combine(dir,"hat.zip");
            stub.send=req=>req.RequestUri.Host switch {
                "api.itch.io" when req.RequestUri.PathAndQuery=="/uploads/6/download?download_key_id=77" && req.Headers.Authorization!=null=>"{url:'https://cdn.itch.zone/test.zip?temporary=true'}",
                "cdn.itch.zone" when req.Headers.Authorization==null=>new string('x',123),
                _=>null
            };
            client.Download(upload,savePath,default).GetAwaiter().GetResult();
            bool refused=false;
            try { client.Download(upload,savePath,default).GetAwaiter().GetResult(); } catch (IOException) { refused=true; }
            Expect(refused && upload.Local(new[]{savePath})=="Name & size match","itch.io separates account auth from file downloads and refuses overwrite");
            string incomplete=Path.Combine(dir,"short.zip");
            stub.send=req=>req.RequestUri.Host=="api.itch.io"?"{url:'https://cdn.itch.zone/test.zip'}":"short";
            try { client.Download(upload,incomplete,default).GetAwaiter().GetResult(); } catch (IOException) {}
            Expect(!File.Exists(incomplete) && Directory.GetFiles(dir,"short.zip.*.partial").Length==0,"itch.io discards incomplete downloads");
            stub.send=req=>req.RequestUri.AbsoluteUri==neff.url && req.Headers.Authorization==null && !req.Headers.Contains("x-api-key")?
                "<meta property='og:type' content='product'><meta property='og:url' content='https://www.artbyneffertity.com/store/example'><meta content='Coat &mdash; Art by Neffertity' property='og:title'><meta property='product:price:amount' content='42'><meta property='og:description' content='A &amp; B'><img class='logo' data-src='https://images.squarespace-cdn.com/logo.png'><img class='ProductItem-gallery-slides-item-image' data-src='https://images.squarespace-cdn.com/content/v1/a.jpg?format=1500w'>":null;
            fetched=Fetch(neff);
            Expect(fetched.values["Name"]=="Coat" && fetched.values["Summary"]=="A & B" && fetched.values["Price"]=="42","Neffertity reads public product metadata anonymously");
            Expect(GalleryIndex.MediaUrls(neff.platform,fetched).Single()=="https://images.squarespace-cdn.com/content/v1/a.jpg","Neffertity selects the product gallery and skips site graphics");
            var d=new Product {name="Hand edited",file=Path.Combine(dir,"stores.assetinfo")};
            stub.send=req=>{
                if (req.RequestUri.ToString()!="https://booth.pm/ja/items/6712229.json" || req.Headers.Authorization!=null || req.Headers.Contains("x-api-key")) return null;
                return @"{id:6712229,name:'Coat',shop:{name:'Example'},description:'One two THREE!',price:'¥ 2,000',is_adult:true,variations:[{name:'Base A',price:2000}],published_at:'2025-03-19T01:20:00Z'}";
            };
            var result=Fetch(b);
            Expect(result.adult && result.values["Variants"].Contains("Base A") && result.values["Released"]=="2025-03-19","BOOTH request is anonymous and preserves variant and warning data");
            Metadata.Record(d,b.platform,b.url,result.values);
            Expect(d.name=="Hand edited" && d.creators=="Example" && d.description=="One two THREE!","Fill missing fields without changing manual metadata");
            stub.send=req=>{
                if (req.RequestUri.Host!="api.gumroad.com" || req.Headers.Authorization?.ToString()!="Bearer "+secret+"g" || req.Headers.Contains("x-api-key")) return null;
                return req.RequestUri.AbsolutePath=="/v2/products"?
                    @"{success:true,products:[{id:'abc',short_url:'https://other.gumroad.com/l/coat'},{id:'def',name:'Coat',short_url:'https://example.gumroad.com/l/abc',custom_permalink:'coat',description:'<p>One <b>two</b> three.</p>',price:1200,currency:'usd'}]}" :
                    @"{success:true,product:{id:'def',name:'Coat',files:[{url:'privateDownload'}],variants:[{title:'Size',options:[{name:'Large'}]}]}}";
            };
            result=Fetch(g);
            Expect(result.values["Product ID"]=="def" && result.values["Price"]=="12.00 USD" && result.values["Variants"].Contains("Large"),"Gumroad custom slug resolves only for the matching seller");
            Metadata.Record(d,g.platform,g.url,result.values);
            Expect(d.description=="One **two** three." && Metadata.Preferred(d,"Description").origins.Any(o=>o.markdown=="One two THREE!"),"Markdown keeps the preferred formatting and the other source");
            const string md="    literal\n\n# Title\n\n- **Example**  \n  [Link](https://example.com)  \n";
            var local=new Product();
            Metadata.Record(local,"Jinxxy",j.url,new Dictionary<string,string>{{"Description",md}},true);
            Expect(local.description==md && StoreMarkdown.FromStore(md)==md,"Markdown preserves indentation, links and hard breaks");
            Expect(StoreMarkdown.FromStore("<blockquote><p>Tip<br>Two</p></blockquote>")=="> Tip  \n> Two" &&
                StoreMarkdown.FromStore("Try <code>this</code>")=="Try `this`","Markdown preserves quotes, line breaks and inline code");
            Metadata.Select(local,"Description",Metadata.Preferred(local,"Description"));
            Metadata.Record(local,"Jinxxy",j.url,new Dictionary<string,string>{{"Description",md.Replace("Title","**Title**")}},true);
            Expect(local.description==md,"Pinned Markdown survives a formatting-only change");
            Metadata.Select(local,"Description",null);
            Expect(local.description.Contains("**Title**"),"Auto restores the latest Markdown");
            var variants=new Product();
            Metadata.Record(variants,"Gumroad",g.url,new Dictionary<string,string>{{"Description","*Sample*"}});
            Metadata.Record(variants,"Jinxxy",j.url,new Dictionary<string,string>{{"Description","**Sample**"}},true);
            Metadata.Record(variants,"Jinxxy",j.url,new Dictionary<string,string>{{"Description","Revised"}},true);
            Expect(Metadata.Choices(variants,"Description").Last().value=="*Sample*","Changed store wording restores the remaining source formatting");
            string html=StoreMarkdown.FromStore("<h2>Intro</h2><ul><li><b>Bold</b> &amp; <em>italic</em></li></ul><a href='https://example.com/a(b)'>Site</a><br><img src='cover.png' alt='Cover'>");
            Expect(html=="## Intro\n\n- **Bold** & *italic*\n\n[Site](https://example.com/a%28b%29)  \n![Cover](cover.png)","Gumroad rich text converts to Markdown");
            Expect(!StoreMarkdown.Preview("**Hi** <size=500>test</size>").Contains("<size=500>") && StoreMarkdown.Preview("**Hi**")=="<b>Hi</b>","Markdown preview only permits generated formatting");
            Expect(ProductLayout.Relationship("Compatible With",true)=="For this asset" && ProductLayout.Relationship("Compatible With",false)=="Compatible with","Relationship labels follow the direction of the link");
            foreach (int width in new[]{320,500,740,1210,1800})
            {
                var sizes=Enumerable.Range(1,50).Select(i=>i%9==0?540f:55+i*2f).ToArray();
                var compact=ProductLayout.Tags(sizes,width,false,out bool more);
                var full=ProductLayout.Tags(sizes,width,true,out bool less);
                Expect(more && less && compact.Last().line==1 && full.Count==sizes.Length &&
                    full.All(p=>p.x+p.width<=width-(p.line==1?100:0)) && full.Take(compact.Count).SequenceEqual(compact),
                    "Tag packing and right-side toggle at width "+width);
            }
            Expect(ProductLayout.Tags(new[]{120f,135f,145f},320,false,out bool excess).Count==3 && !excess,"Exactly two tag lines need no toggle");
            foreach (int width in new[]{360,619,620,759,760,1318,1920})
            {
                var columns=ProductLayout.Columns(width,true);
                Expect(columns.details>=300 && columns.gallery>=250 && (width<760
                    ? columns.details==columns.gallery
                    : columns.gallery<=480 && columns.gallery+columns.details+24<=width-56),
                    "Product page has room for gallery and actions at "+width);
                var noMedia=ProductLayout.Columns(width,false);
                Expect(noMedia.gallery<=82 && noMedia.details>=columns.details,"Without a gallery the overview uses the available width at "+width);
            }
            Expect(ProductLayout.ShowSummary(340,220,100) && !ProductLayout.ShowSummary(330,220,100),
                "A long package name takes priority over the optional summary");
            var overview=new Listing{main=new Part{data=new Product{category="Avatars",compatibility="Avatars only"}},dependency="Dependencies Unknown"};
            Expect(ProductLayout.OverviewTag("AudioLink",overview) && ProductLayout.OverviewTag("Missing Files",overview) &&
                !ProductLayout.OverviewTag("Avatars",overview) && !ProductLayout.OverviewTag("Platform Unknown",overview) &&
                !ProductLayout.OverviewTag(overview.dependency,overview),"Overview chips retain features and warnings without repeating status");
            var reserved=ProductLayout.Tags(new[]{180f,240f},320,false,out _,reserveToggle:true);
            Expect(reserved.Count==2 && reserved.Last().width<=220,"All tags button stays clear of a long second-row tag");
            Expect(d.storeFacts.Single(f=>f.field=="Description").origins.Count==2 && Metadata.Preferred(d,"Price").Best.platform=="Gumroad","Ignore markup, punctuation and case while preserving both sources");
            stub.send=req=>{
                if (req.RequestUri.Host!="api.creators.jinxxy.com" || req.Headers.GetValues("x-api-key").Single()!=secret || req.Headers.Authorization!=null) return null;
                return req.RequestUri.AbsolutePath switch {
                    "/v1/me"=>"{username:'Example',name:'Shop'}",
                    "/v1/products"=>"{results:[{id:'123',name:'Coat'}],page_count:1}",
                    "/v1/products/123"=>"{id:'123',name:'Coat',url:'https://jinxxy.com/Example/Coat',base_price:12,currency_code:'USD',tags:['PC'],versions:[{name:'A',price:8}]}",
                    _=>null
                };
            };
            Expect(Fetch(j).choices.Single().id=="123","Jinxxy custom slugs offer authorized product choices");
            j.id="123"; result=Fetch(j);
            Expect(result.values["Tags"]=="PC" && !result.values.ContainsKey("Description"),"Missing Jinxxy descriptions stay unknown");
            j.slug="Other";
            Expect(Fetch(j).values.Count==0,"Reject mismatched Jinxxy ID and link");
            j.slug="Coat";
            Metadata.Record(d,j.platform,j.url,result.values);
            void Describe(StoreLink source,string text)=>Metadata.Record(d,source.platform,source.url,new Dictionary<string,string>{{"Description",text}},true);
            Describe(j,"One three two");
            Expect(d.description=="One three two" && Metadata.Choices(d,"Description").Count()==2,"Jinxxy text takes priority and word order matters");
            Metadata.Select(d,"Description",Metadata.Choices(d,"Description").Last());
            Describe(j,"A newer text");
            Expect(d.description=="One **two** three." && Metadata.Choices(d,"Description").Count()==3,"Pinned alternative survives refresh with history");
            Metadata.Select(d,"Description",null);
            Expect(d.description=="A newer text","Restore default priority");
            d.description="Private revision";
            Describe(g,"Gumroad replacement");
            Expect(d.description=="Private revision","Hand edits stop automatic replacement");
            Metadata.Select(d,"Description",null);
            Store.Save(d);
            var again=Store.Load<Product>(d.file);
            Expect(again.description=="A newer text" && again.storeFacts.Any(f=>f.value=="Private revision") &&
                !Store.Json(again).Contains(secret) && !Store.Json(again).Contains("privateDownload"),"Sidecar retains alternatives without credentials or signed downloads");
            stub.send=req=>null;
            Expect(Fetch(j).error!="" && Fetch(j).values.Count==0,"API denials never produce valid replacement data");
            var rycia=new Product {name="Revia",creators="Example",notes="sensitive notes"};
            var shopLink=new Link {url="https://rycia-soulblight.net/shop/revia/?ref=tracking"};
            rycia.links.Add(shopLink);
            Expect(RyciaShop.Sources(rycia).Single().slug=="revia" && !RyciaShop.Eligible(new Product {creators="NotRycia"}),"Explicit shop link overrides the creator check for automatic lookup");
            rycia.contributors.Add(new Credit {name="Rycia Soulblight",role="Creator"});
            Expect(RyciaShop.Sources(rycia).Single().url==RyciaShop.Catalog+"/revia" &&
                RyciaShop.Eligible(new Product {creators="Rycia & Arankay"}),"Shop supports contributor, co-creator and explicit URL");
            rycia.links.Clear();
            const string card="<a href='/shop/revia' data-rating='suggestive' data-primary-category='Avatar'><img alt='Révia'></a>";
            var auto=RyciaShop.Sources(rycia).Single();
            Expect(RyciaShop.Match(auto,card+card.Replace("/revia","/other"))==null,"Ambiguous shop titles need an explicit link");
            stub.send=req=>{
                if (req.RequestUri.Host!=RyciaShop.Host || req.RequestUri.Query!="" || req.Headers.Authorization!=null || req.Headers.Contains("x-api-key")) return null;
                return req.RequestUri.AbsolutePath switch {
                    "/shop/"=>card+card,
                    "/shop/revia/"=>"<main><h1>Révia</h1><h2>Avatar</h2><a href='https://jinxxy.com/Rycia/revia'><div class='price-wrapper'><span>$5</span> <span>.25</span></div></a><div class='markdown-content'><p>Test &amp; sample</p></div></main>",
                    _=>null
                };
            };
            var site=Fetch(auto);
            Expect(site.adult && site.values["Name"]=="Révia" && site.values["Description"]=="Test & sample" &&
                site.values["Price"].Contains("$5.25") && site.values["Category"]=="Avatar","Anonymous shop lookup matches locally with accent folding and content warning");
            Metadata.Record(d,auto.platform,auto.url,site.values);
            Expect(d.description=="A newer text" && Metadata.Choices(d,"Description").Any(f=>f.value=="Test & sample"),"Rycia source retains existing description priority and alternatives");
        }
        static void CheckPurchaseFiles(string dir)
        {
            var source=Path.Combine(dir,"sample order.png");
            var folder=Path.Combine(dir,"receipts");
            File.WriteAllText(source,"dummy receipt");
            var product=new Product {name="Test",purchases={new Purchase()}};
            var file=Receipt.Stage(source);
            product.purchases[0].attachments.Add(file);
            Expect(!File.Exists(file.Location(folder)) && !Store.Json(product).Contains("pending") && !Store.Json(product).Contains("dummy receipt"),"Purchase files are staged privately until save");
            try { Receipt.SavePending(product,folder,()=>throw new IOException()); } catch (IOException) {}
            Expect(!File.Exists(file.Location(folder)) && File.Exists(source) && file.pending==source,"Failed sidecar commit rolls back the local copy only");
            string record="";
            Receipt.SavePending(product,folder,()=>record=Store.Json(product));
            var loaded=Store.Parse<Product>(record).purchases.Single().attachments.Single();
            Expect(loaded.pending=="" && File.ReadAllText(loaded.Location(folder))=="dummy receipt" && File.Exists(source),"Purchase attachment survives a sidecar round trip without moving original");
            Expect(!new Receipt {id=file.id,name=@"..\outside.png"}.Valid() && !new Receipt {id="../",name="outside.png"}.Valid(),"Attachment references cannot escape the private folder");
            Expect(Media.VideoIdentity(@"D:\Clips\Demo.mp4")==Media.VideoIdentity("d:/clips/./demo.mp4") &&
                Media.VideoIdentity("d:/clips/demo.mp4")!=Media.VideoIdentity("d:/other/demo.mp4"),"Identify duplicate local video windows by canonical path");
            Expect(Media.VideoIdentity("https://youtu.be/1234567890A")==Media.VideoIdentity("https://www.youtube.com/watch?v=1234567890A&t=12") &&
                Media.VideoIdentity("https://youtu.be/1234567890A")!=Media.VideoIdentity("https://youtu.be/1234567890a"),"Match YouTube URL variants while preserving ID case");
        }
        static void CheckSidebar(string dir)
        {
            var settings=new Settings {tags="Handmade,Unused",categories="Unused Category"};
            var scan=new Scan();
            var catalog=new Catalog();
            var filter=new Filter {query="no match",category="Worlds",scope="Worlds"};
            Dictionary<string,string[]> Options()
            {
                catalog.Build(scan,settings,filter.ShowAdult);
                return filter.SidebarGroups(catalog,settings);
            }
            Expect(Options().Values.All(list=>list.Length==0),"Empty library has no sidebar categories, tags or warnings");
            var product=new Product {name="Base",category="Avatars",compatibility="Avatars only",
                file=Path.Combine(dir,"sidebar.assetinfo"),sources="Booth",tags="Handmade,Stitched,Worlds",
                suppressed="AudioLink",rankPC="Good",rankAndroid="Very Poor",licenseLabels="MIT"};
            var part=new Part {data=product,defaults="AudioLink,PhysBones"};
            scan.parts.Add(part);
            var groups=Options();
            Expect(groups["Product type"].SequenceEqual(new[]{"Avatars"}) && groups["Compatibility"].SequenceEqual(new[]{"Avatars only"}) &&
                groups["Library"].SequenceEqual(new[]{"Recently Added",Filter.StoreLinks}),"Sidebar uses actual categories independently of search, scope and same-name tags");
            Expect(groups["Available from"].SequenceEqual(new[]{"Booth"}) && groups["Acquired from"].Length==0,
                "Sidebar keeps store sources separate from purchases");
            Expect(groups["Custom"].SequenceEqual(new[]{"Handmade","Stitched"}) && groups["Features"].SequenceEqual(new[]{"PhysBones"}) &&
                groups["License type"].SequenceEqual(new[]{"MIT"}) && groups["Commercial use"].Length==0,
                "Sidebar respects custom, inherited, suppressed and license tags");
            Expect(groups["Performance"].SequenceEqual(new[]{"PC · Good or better","PC · Medium or better","PC · Poor or better","Android · Very Poor"}) &&
                groups["Platforms"].SequenceEqual(new[]{"PC","Android"}),"Sidebar shows independent performance tags only for represented platforms");
            product.favorite=true;
            product.purchases.Add(new Purchase {platform="Jinxxy"});
            product.tags+=", iOS";
            groups=Options();
            Expect(groups["Acquired from"].SequenceEqual(new[]{"Acquired · Jinxxy"}) && groups["Library"].Contains("Favorites") &&
                groups["Performance"].Contains("iOS · Unknown"),"Sidebar updates when purchases, favorites and platform change");
            product.purchases.Clear();
            product.favorite=false;
            groups=Options();
            Expect(groups["Acquired from"].Length==0 && !groups["Library"].Contains("Favorites") &&
                Filter.Groups(settings)["Acquired from"].Contains("Acquired · Jinxxy"),"Sidebar drops last use without changing editor choices");
            product.tags="Suggestive,Stitched";
            groups=Options();
            Expect(groups[Filter.Content].SequenceEqual(new[]{"Suggestive"}) && groups["Custom"].Length==0 &&
                groups["Product type"].Length==0,"Sidebar can reveal a hidden product without exposing its private tags");
            filter.Cycle(Filter.Content,"Suggestive");
            Expect(Options()["Custom"].SequenceEqual(new[]{"Stitched"}),"Sidebar restores allowed product tags");
        }

        static void CheckPatreonAndRedSim(string dir)
        {
            StoreLink Read(string address)=>StoreLink.Read(new Link{url=address});
            var post=Read("patreon.com/posts/asset-demo-123?secret=gone");
            Expect(post.platform=="Patreon" && post.Directory && post.url=="https://www.patreon.com/posts/123" &&
                Read("www.patreon.com/c/creator/posts/123").url==post.url && Read("patreon.com/shop/coat-42").ReferenceOnly,
                "Patreon direct posts deduplicate and shop items stay browser-only");
            Expect(Read("patreon.com.evil.test/posts/123")==null && Read("patreon.com/posts/abc")==null &&
                Read("patreon.com/file?h=123&i=999")==null,"Reject Patreon lookalikes and file grants as product references");
            var stub=new StoreStub();
            var config=new Settings();
            using var client=new StoreClient(config,stub);
            StoreResult Fetch(StoreLink link)=>client.Fetch(link,CancellationToken.None).GetAwaiter().GetResult();
            int calls=0;
            stub.send=req=>{calls++;return null;};
            Expect(Fetch(post).error!="" && calls==0,"Do not attempt Patreon requests without a token");
            const string secret="test-bearer-123456";
            config.patreonProtected=StoreCredentials.Seal(secret);
            Expect(!Store.Json(config).Contains(secret) && StoreCredentials.Open(Store.Copy(config).patreonProtected)==secret,"Patreon token protected for local settings");
            string json=@"{data:{id:'123',type:'post',attributes:{title:'Test',content:'<p>Hello <b>friend</b></p><img src=""https://c10.patreonusercontent.com/art.png?key=private""><img src=""https://other.test/a.jpg""><a href=""https://c10.patreonusercontent.com/art.zip?key=private"">Get</a>',published_at:'2025-02-13T00:00:00Z',is_public:true,tiers:[1],embed_url:'https://youtu.be/abcdefghijk'},relationships:{campaign:{data:{id:'9',type:'campaign'}}}},included:[{type:'campaign',id:'8',attributes:{name:'Wrong'}},{type:'campaign',id:'9',attributes:{name:'Right',vanity:'right',is_nsfw:true}}]}";
            stub.send=req=>req.RequestUri.GetLeftPart(UriPartial.Path)=="https://www.patreon.com/api/oauth2/v2/posts/123" &&
                req.Headers.Authorization?.ToString()=="Bearer "+secret && !req.RequestUri.Query.Contains(secret)?json:null;
            var result=Fetch(post);
            Expect(result.error=="" && result.values["Creator"]=="Right" && result.adult && result.values["Post published"]=="2025-02-13" &&
                !result.values.ContainsKey("Released") && result.values["Description"].Contains("**friend**") && result.values["Videos"].EndsWith("abcdefghijk"),
                "Patreon post metadata matches exact campaign, post date, markup and video");
            Expect(!Store.Json(result.values).Contains("private") && GalleryIndex.MediaUrls("Patreon",result).Single().Contains("art.png") &&
                result.patreon.downloads.Count==1,"Separate temporary Patreon media from saved metadata");
            json=json.Replace("is_public:true","is_public:false");
            var restricted=Fetch(post);
            Expect(!restricted.values.ContainsKey("Description") && restricted.patreon.privateText.Contains("friend") &&
                !GalleryIndex.MediaUrls("Patreon",restricted).Any() && !restricted.values.ContainsKey("Videos"),"Keep gated text out of the sidecar, translator and automatic gallery");
            json=json.Replace("id:'123'","id:'124'");
            Expect(Fetch(post).error!="","Reject mismatched Patreon posts");
            stub.send=req=>req.RequestUri.AbsolutePath.EndsWith("/identity")?
                "{data:{relationships:{memberships:{data:[{id:'2',type:'member'}]}}},included:[{type:'member',id:'2',attributes:{patron_status:'active_patron'},relationships:{campaign:{data:{id:'9'}},currently_entitled_tiers:{data:[{id:'44'}]}}},{type:'tier',id:'44',attributes:{title:'Gold'}}]}":null;
            Expect(client.PatreonMembership(result.patreon,default).GetAwaiter().GetResult()=="Active membership  ·  Gold","Membership and active tiers are scoped to the linked campaign");

            string target=Path.Combine(dir,"from-patreon.zip"),project=Path.Combine(dir,"sample-project");
            string address=result.patreon.downloads.Single();
            bool rejected=false;
            try { result.patreon.Download(address,target,project,default,new ImageStub(Encoding.UTF8.GetBytes("<html>Not a file</html>"))); }
            catch (InvalidDataException) { rejected=true; }
            Expect(rejected && !File.Exists(target) && !Directory.GetFiles(dir,"*.partial").Any(),"Reject login page downloads without publishing a file");
            byte[] zip;
            using (var stream=new MemoryStream())
            {
                using (var archive=new ZipArchive(stream,ZipArchiveMode.Create,true)) archive.CreateEntry("sample");
                zip=stream.ToArray();
            }
            result.patreon.Download(address,target,project,default,new ImageStub(zip));
            Expect(File.ReadAllBytes(target).SequenceEqual(zip),"Explicit Patreon CDN transfer uses no authorization header and preserves bytes");
            rejected=false;
            try { Patreon.CopyPackage(target,target,project,default); } catch(IOException){rejected=true;}
            Expect(rejected,"Never overwrite a local download");
            Directory.CreateDirectory(project);
            rejected=false;
            try { Patreon.CopyPackage(target,Path.Combine(project,"file.zip"),project,default); } catch(IOException){rejected=true;}
            Expect(rejected && !File.Exists(Path.Combine(project,"file.zip")),"Patreon transfer refuses the active Unity project");
            string copied=Path.Combine(dir,"copy.zip");
            Patreon.CopyPackage(target,copied,project,default);
            Expect(File.Exists(target) && File.ReadAllBytes(copied).SequenceEqual(zip),"Add a browser download without moving the original");
            var red=Read("sim.red/en/assets/coat?src=example");
            Expect(red.url=="https://sim.red/en/assets/coat/" && Read("sim.red/jp/assets/coat/").platform=="RedSim" && Read("sim.red/en/")==null,"RedSim recognizes both asset locales and ignores the catalog root");
            stub.send=req=>req.RequestUri.AbsoluteUri==red.url && req.Headers.Authorization==null?
                @"<section class=""asset-stage""><h1>Coat</h1><img src=""../../../media/assets/coat/cover.jpg""><img src=""/media/assets/other/cover.png""><a class=""icon-link--store"" href=""https://www.patreon.com/posts/coat-123""></a></section><section id=""panel-description""><p>Demo</p></section><section id=""panel-license""><a class=""support-link"" href=""https://booth.pm/downloadables/999"">License</a></section>":null;
            var redResult=Fetch(red);
            Expect(redResult.error=="" && redResult.values["Description"]=="Demo" && redResult.values["Purchase pages"]==post.url &&
                GalleryIndex.MediaUrls(red.platform,redResult).Single()=="https://sim.red/media/assets/coat/cover.jpg","RedSim limits previews and store candidates to the asset");
            var draft=new Product();
            RedSim.AddReferences(draft,redResult);
            RedSim.AddReferences(draft,redResult);
            Expect(draft.links.Single().type=="License","RedSim license links deduplicate and offers require review");
            if (Environment.GetEnvironmentVariable("TOOLBOX_REDSIM_LIVE")=="1")
            {
                using var live=new StoreClient(new Settings());
                var asset=live.Fetch(Read("https://sim.red/en/assets/gpu-infinite-grass/"),default).GetAwaiter().GetResult();
                Expect(asset.error=="" && asset.values["Name"]=="GPU Infinite Grass" &&
                    asset.values["Purchase pages"].Contains("https://www.patreon.com/posts/150937086") &&
                    GalleryIndex.MediaUrls("RedSim",asset).Count()>=2,"Live RedSim lookup through Toolbox HTTPS client "+asset.error);
            }
            var samples=Environment.GetEnvironmentVariable("TOOLBOX_REDSIM_SAMPLES");
            if (string.IsNullOrEmpty(samples)) return;
            foreach (string slug in new[]{"gpu-infinite-grass","flexicurve"})
            {
                var sample=Read("https://sim.red/en/assets/"+slug+"/");
                var parsed=RedSim.Parse(sample,File.ReadAllText(Path.Combine(samples,slug+".html")));
                Expect(parsed.values["Purchase pages"].Split('\n').Length==3 && parsed.values.ContainsKey("Price") &&
                    parsed.values.ContainsKey("Terms") && parsed.values.ContainsKey("Setup guide") &&
                    GalleryIndex.MediaUrls(sample.platform,parsed).Count()>=7 && parsed.values.ContainsKey("License URL"),"Real RedSim catalog markup for "+slug);
            }
        }

        static void CheckKaycee()
        {
            var link=new Link {url="www.kayceecore.com/b/izSB5/?gi=tracking#ref"};
            StoreLink.Normalize(link);
            var source=StoreLink.Read(link);
            Expect(link.url=="https://kayceecore.com/b/izSB5" && source.platform=="Kayceecore" && source.Directory &&
                StoreLink.CreatorPage(link)=="https://kayceecore.com/","Kayceecore exact product URL, private tracking removed");
            Expect(new[]{"kayceecore.com","kayceecore.com/collection/avatars","kayceecore.com/d/abc","kayceecore.com/b/abc/checkout","kayceecore.com.example/b/abc"}
                .All(url=>StoreLink.Read(new Link{url=url})==null),"Kayceecore rejects unrelated URLs");
            const string html=@"<link rel='canonical' href='https://kayceecore.com/b/izSB5'>
                <meta property='og:title' content='Example &amp; Outfit'><meta property='og:image' content='https://assets.payhip.com/cover.png'>
                <script type='application/ld+json'>{""@type"":""Product"",""description"":""A model"",""image"":[""https://assets.payhip.com/back.webp"",""https://bad.example/p.png""],""offers"":{""price"":12,""priceCurrency"":""USD""}}</script>";
            var stub=new StoreStub {send=request=>request.RequestUri.AbsoluteUri==link.url && request.Headers.Authorization==null &&
                !request.Headers.Contains("x-api-key")?html:null};
            using var client=new StoreClient(new Settings(),stub);
            var result=client.Fetch(source,default).Result;
            Expect(result.values["Name"]=="Example & Outfit" && result.values["Price"]=="12 USD" &&
                result.values[Metadata.Description]=="A model" && result.values["Creator"]=="Kayceecore","Kayceecore public metadata without credentials");
            Expect(GalleryIndex.MediaUrls(source.platform,result).Count()==2,"Kayceecore trusts only store preview images");
            Expect(StoreFields.Kayceecore(source,html,true).values.Count==result.values.Count,"Kayceecore offline HTML import");
            foreach (string invalid in new[]{html.Replace("izSB5","izsb5"),"<meta property='og:title' content='Other'>","<title>Attention Required! | Cloudflare</title>"})
            {
                bool rejected=false;
                try { StoreFields.Kayceecore(source,invalid,true); } catch (InvalidDataException) { rejected=true; }
                Expect(rejected,"Kayceecore mismatched or unverified HTML rejected");
            }
            Expect(PackageLinks.Parse(new string('a',64),"{\"links\":[\""+link.url+"\"]}").links.Single()==link.url,"Kayceecore hash database reference");
        }
        static void CheckStorePage(string dir)
        {
            var samples=new Dictionary<string,string>{
                ["en"]="This outfit is compatible with your avatar.",
                ["de"]="Dieses Modell ist nur für den Avatar.",
                ["es"]="Este modelo es para tu avatar.",
                ["fr"]="Ce modèle est pour votre avatar.",
                ["pt"]="Este modelo é para o seu avatar.",
                ["ja"]="これはアバター用の衣装です。",
                ["ko"]="아바타를 위한 의상입니다.",
                ["zh"]="这是你的虚拟形象服装。"
            };
            var local=Path.Combine(dir,"local-only");
            foreach (var sample in samples)
                Expect(MyMemory.Translate(local,"",sample.Value,sample.Key,default,new StoreStub{send=_=>throw new Exception()}).text==sample.Value &&
                    !Directory.Exists(local),"Local detection skips quota "+sample.Key);
            Expect(MyMemory.Detect("VRChat")=="" && MyMemory.Detect("アバター向けの衣装です。")!="en","Uncertain and foreign descriptions remain eligible");
            var scan=new Scan();
            Part PartFor(string name)
            {
                var target=new Part{data=new Product{name=name,file=Path.Combine(dir,name+".assetinfo")}};
                scan.parts.Add(target);
                return target;
            }
            var a=PartFor("one"); var b=PartFor("two"); var c=PartFor("three");
            a.data.relations.Add(new Relation{kind="Related To",id=b.data.id});
            b.data.relations.Add(new Relation{kind="Related To",id=c.data.id});
            var catalog=new Catalog();
            catalog.Build(scan);
            Listing Find(Part p)=>catalog.Find(p.data.id);
            Expect(Find(b).relations.Count==2 && Find(c).relations.Single().id==b.data.id,"Related To is bidirectional across multiple neighbors");
            catalog.EditRelated(Find(b),b.data);
            b.data.relations.RemoveAll(r=>r.id==a.data.id);
            catalog.SaveRelated(Find(b),b.data);
            b.data=Store.Copy(b.data);
            catalog.Build(scan);
            Expect(Find(a).relations.Count==0 && Find(b).relations.Single().id==c.data.id,"Reverse removal survives reload without affecting another link");
            catalog.EditRelated(Find(a),a.data);
            a.data.relations.Add(new Relation{kind="Related To",id=b.data.id});
            catalog.SaveRelated(Find(a),a.data); catalog.Build(scan);
            Expect(Find(a).relations.Count==1 && Find(b).relations.Count==2,"Related To can be restored");
            const string movie="https://cdn.example.org/clip.mp4?v=5";
            c.data.tutorials.Add(new Tutorial {url=movie}); catalog.Build(scan);
            Expect(Find(c).videos.Single().url==movie && Media.VideoIdentity(movie)!="" && Media.Remote("https://cdn.example.org/test.av1") &&
                !Media.Remote("https://name:pass@cdn.example.org/test.mp4") && !Media.Remote("http://localhost/test.mp4"),"HTTPS videos keep URLs and reject credentials");
            var source=StoreLink.Read(new Link{url="https://shader.gay/products/vrchat-ground-shadow-ultra"});
            string html=@"<meta property='og:url' content='https://shader.gay'><meta property='og:title' content='Ground'>
                <meta property='og:description' content='Shadow'><meta property='og:image' content='https://shader.gay/assets/products/ground/landing.png'>
                <img src='/assets/products/ground/thumbnail.webp'>
                <a href='https://ground.shader.gay/lemonsqueezy'><span>€6.99</span></a>
                <a href='https://ground.shader.gay/gumroad'>€8.99</a>
                <a href='https://docs.shader.gay/ground/'>Documentation</a>
                <a href='https://www.youtube.com/watch?v=tPCeFLmnb54'>Showcase</a>";
            var result=StoreFields.DirectoryPage(source,html);
            var product=new Product();
            StoreFields.ApplyShaderLinks(product,result,false);
            StoreFields.ApplyShaderLinks(product,result,false);
            Expect(product.links.Count==3 && product.tutorials.Single().title=="Showcase" &&
                GalleryIndex.MediaUrls(source.platform,result).Count()==2 && result.values["Price"].Contains("Lemon Squeezy €6.99") &&
                result.values["Price"].Contains("Gumroad €8.99"),"Shader catalog offers, documentation and media");
            if (Environment.GetEnvironmentVariable("TOOLBOX_SHADER_SMOKE")=="1")
            {
                using var client=new StoreClient(new Settings());
                var live=client.Fetch(source,default).Result;
                Expect(live.values.ContainsKey("Price") && live.values.ContainsKey("Videos") && live.values.ContainsKey("Documentation") &&
                    GalleryIndex.MediaUrls(source.platform,live).Any(),"Live shader.gay page through Toolbox client");
            }
        }
        static void CheckVisibilityAndTitles(string dir)
        {
            var s=new Settings {capitalizeTitles=true};
            Expect(Titles.Display("the tide of the sea",s)=="The Tide of the Sea","Title articles and prepositions");
            Expect(Words.Category("Prefabs")==Words.Category("Systems") && s.Categories.Count(x=>x=="Prefabs & Systems")==1,"Shared prefab category");
            Expect(new[]{"VKet","V-ket","Vket"}.All(x=>s.Creator(x)=="Virtual Market" && new TagMap(s.tagAliases).Key(x)=="Virtual Market"),"Virtual Market aliases");
            var d=new Product {name="Ultra",creators="Furality",hideListing=true,file=Path.Combine(dir,"[Furality] Ultra","test.assetinfo")};
            var p=new Part {data=d};
            Expect(Scanner.ResetTitle(p)=="Ultra" && RyciaShop.LicenseTerms(d)==RyciaShop.FuralityTerms,"Furality title and license");
            var portal=PackageLinks.Parse(new string('a',64),"{\"links\":[\"https://furality.online/accounts\"]}");
            Expect(portal.VersionKey("hash")==null,"Account portal is never a shared product identity");
            var scan=new Scan(); scan.parts.Add(p);
            var catalog=new Catalog(); catalog.Build(scan,s);
            var filter=new Filter {scope="All"};
            var history=new Dictionary<string,long>();
            Expect(!filter.Results(catalog,history).Any() && filter.SidebarGroups(catalog,s)[Filter.Visibility].Contains(Filter.Hidden),"Hidden by default with discoverable control");
            filter.Cycle(Filter.Visibility,Filter.Hidden);
            Expect(filter.Results(catalog,history).Count()==1 && Store.Parse<Filter>(Store.Json(filter)).hiddenState==-1,"Hidden is session-only");
            filter.Cycle(Filter.Visibility,Filter.Hidden);
            Expect(filter.hiddenState==1 && filter.Results(catalog,history).Count()==1,"Positive hidden filter");
            d.tags="NSFW"; catalog.Build(scan,s);
            Expect(!filter.Results(catalog,history).Any(),"Hidden filter respects adult exclusion");
            GalleryDraft.SetHidden(p,d,"test.png",true);
            GalleryDraft.SetHidden(p,d,p.Resolve("test.png"),true);
            Expect(d.hidden.Count==1,"Media visibility is idempotent across relative and absolute paths");
            GalleryDraft.SetHidden(p,d,"test.png",false);
            Expect(d.hidden.Count==0,"Media can be restored");
        }
        static void CheckStoreLinks(string dir)
        {
            var settings=new Settings();
            var scan=new Scan();
            var catalog=new Catalog();
            var filter=new Filter {scope="All"};
            Product Add(string name)
            {
                var p=new Product {name=name,file=Path.Combine(dir,name+".assetinfo")};
                scan.parts.Add(new Part { data=p });
                return p;
            }
            var missing=Add("Missing");
            missing.sources="Jinxxy";
            missing.tags="Store Links";
            missing.purchases.Add(new Purchase {platform="Booth"});
            foreach (var type in new[]{"Creator","Documentation","License","Other"})
                missing.links.Add(new Link {type=type,url="https://example.org/page"});
            missing.links.Add(new Link {url=" "});
            missing.links.Add(new Link {url="malformed address"});
            missing.favorite=true;
            var single=Add("Direct");
            var merged=Add("Merged");
            var child=Add("Secondary");
            merged.merged.Add(child.id);
            catalog.Build(scan,settings);
            Expect(filter.SidebarGroups(catalog,settings)["Library"].Contains(Filter.StoreLinks),
                "Store Links filter remains usable when every listing is missing links");
            single.links.Add(new Link {url="jinxxy.com/Shop/Item"});
            child.links.Add(new Link {url="https://custom.example.org/product"});
            catalog.Build(scan,settings);
            string Matches()=>string.Join(",",filter.Results(catalog,new Dictionary<string,long>()).Select(i=>i.Data.name).OrderBy(n=>n));
            void Cycle()=>filter.Cycle("Library",Filter.StoreLinks);
            Cycle();
            Expect(Matches()=="Direct,Merged","Positive Store Links includes custom shops and secondary merged locations");
            filter.Cycle("Library","Favorites");
            Expect(Matches()=="","Store Links narrows other attributes independently");
            filter.Remove("Library|Favorites");
            Cycle();
            Expect(Matches()=="Missing","Negative Store Links ignores purchases, tags, other references and malformed URLs");
            filter=Store.Parse<Filter>(Store.Json(filter));
            filter.Restore(false,settings);
            Expect(Matches()=="Missing","Negative Store Links survives preference reload");
            missing.links.Add(new Link {url="https://booth.pm/items/12345"});
            catalog.Build(scan,settings);
            Expect(Matches()=="","Store Links updates after saving a product link");
            child.links.Clear();
            catalog.Build(scan,settings);
            Expect(Matches()=="Merged","Store Links detects removal of the last merged product link");
            Cycle();
            Expect(Matches()=="Direct,Merged,Missing","Neutral Store Links returns linked and unlinked products");
        }

        static void CheckTagRules(string dir)
        {
            var settings=Store.Parse<Settings>("{}");
            var original=settings.tagAliases.Single(r=>r.preferred=="Android");
            Expect(Words.Split(original.aliases).Contains("Quest") && settings.creatorAliases.Count==0,"Old profiles receive editable default tag rules");
            var draft=Store.Copy(settings);
            draft.tagAliases.Single(r=>r.preferred=="Android").RenameTag("Headset");
            var hats=new AliasRule {preferred="Hats",aliases="Headwear, Caps"};
            draft.tagAliases.Insert(0,hats);
            draft.tagAliases.Add(new AliasRule {preferred="Helmets",aliases="Caps, Armour"});
            draft.tags="Headwear, Caps, hats";
            Expect(original.preferred=="Android" && settings.tagAliases.Count+2==draft.tagAliases.Count,"Tag rule drafts stay isolated until save");
            draft.file=Path.Combine(dir,"tag-rules.json");
            Store.Save(draft);
            var saved=Store.Load<Settings>(draft.file);
            var map=new TagMap(saved.tagAliases);
            Expect(map.error=="" && map.conflicts.SequenceEqual(new[]{"Caps"}) && map.Key(" CAPS ")=="Hats" &&
                map.Key("capsule")=="capsule" && map.Key("Armour")=="Helmets","Tag rules round-trip with whole-name matches and first priority");
            Expect(map.Key("Quest")=="Android" && map.Display("Android")=="Headset" &&
                Filter.Display(map,"Performance","Android · Good or better")=="Headset · Good or better",
                "Renamed platform aliases preserve rank identity");
            var scan=new Scan();
            var part=new Part {data=new Product {name="One",file=Path.Combine(dir,"tags.assetinfo"),category="Avatars",
                rankAndroid="Good",tags="Caps, Headwear, Quest",suppressed="Helmets"},defaults="Armour"};
            scan.parts.Add(part);
            var catalog=new Catalog();
            catalog.Build(scan,saved);
            var item=catalog.items.Single();
            var filter=new Filter();
            filter.states["Custom|Caps"]=1;
            filter.Restore(false,saved);
            var options=filter.SidebarGroups(catalog,saved);
            Expect(options["Custom"].SequenceEqual(new[]{"Hats"}) && item.tags.Contains("Hats") &&
                !item.tags.Overlaps(new[]{"Headwear","Caps","Helmets","Armour"}),"Tag rules collapse manual, default and suppressed values");
            filter.query="caps headwear hats headset";
            filter.Cycle("Performance","Android · Good or better");
            Expect(filter.states.ContainsKey("Custom|Hats") && filter.Results(catalog,new Dictionary<string,long>()).Single()==item,
                "Saved filters, preferred tag and alias searches match the grouped product");
            var last=saved.tagAliases.Last();
            saved.tagAliases.Remove(last); saved.tagAliases.Insert(0,last);
            Expect(new TagMap(saved.tagAliases).Key("caps")=="Helmets","Reordering tag rules changes priority");
            saved.tagAliases.Clear();
            Store.Save(saved);
            saved=Store.Load<Settings>(saved.file);
            catalog.Build(scan,saved);
            item=catalog.items.Single();
            Expect(saved.tagAliases.Count==0 && catalog.tagMap.Key("Quest")=="Quest" &&
                item.tags.IsSupersetOf(new[]{"Headwear","Caps","Quest"}) && !item.tags.Contains("Hats") &&
                part.data.tags=="Caps, Headwear, Quest","Removing tag rules restores source tags and stays removed after reload");
            saved.tagAliases=TagMap.DefaultRules();
            Expect(new TagMap(saved.tagAliases).Key("Quest")=="Android","Restore original tag aliases");
            Expect(new TagMap(new[]{new AliasRule {preferred="Ordinary",aliases="NSFW"}}).error!="" &&
                new TagMap(new[]{new AliasRule {preferred="PC",aliases="iOS"}}).error!="",
                "Tag rule validation protects content warnings and independent platform ranks");
        }

        static void CheckPlatformTags(string dir)
        {
            var settings=new Settings {tags="Quest, Android / Quest, PCVR, ModularAvatar, PhysBone, Embroidery"};
            settings.Validate();
            Expect(settings.tags.StartsWith("Quest, Android / Quest, PCVR") &&
                Filter.Groups(settings)["Custom"].SequenceEqual(new[]{"Embroidery"}),"Aliases appear once under built-in groups");
            var scan=new Scan();
            var catalog=new Catalog();
            var a=new Product {file=Path.Combine(dir,"rank-a.assetinfo"),name="A",category="Avatars",rankPC="Good",rankAndroid="Poor",
                tags="Quest, Android, FBT, VRC Fury, FaceTracking, Full Body Tracking",suppressed="PhysBone"};
            var b=new Product {file=Path.Combine(dir,"rank-b.assetinfo"),name="B",category="Avatars",rankPC="Poor",rankAndroid="Good"};
            var c=new Product {file=Path.Combine(dir,"rank-c.assetinfo"),name="C",category="Prefabs",tags="Quest Log,Mobile"};
            var variant=new Variant {platform="android / QUEST",variant="Quest",path="Quest.unitypackage"};
            a.packages.Add(variant);
            a.Validate();
            Expect(TagMap.Default.Key(variant.platform)=="Android" && variant.variant=="Quest" && variant.path=="Quest.unitypackage" &&
                a.tags.Contains("Quest") && a.suppressed=="PhysBone",
                "Normalize platform tags without rewriting original metadata or file names");
            var part=new Part {data=a,defaults="Oculus Quest, Phys Bones"};
            scan.parts.Add(part);
            scan.parts.Add(new Part {data=b});
            scan.parts.Add(new Part {data=c});
            catalog.Build(scan);
            var tags=catalog.Find(a.id).tags;
            Expect(tags.Contains("Android") && !tags.Contains("Quest") && !tags.Contains("Platform Unknown") && !tags.Contains("PhysBones"),
                "Inherited and suppressed aliases use the same canonical tags");
            Expect(!catalog.Find(c.id).tags.Contains("Android") && catalog.Find(c.id).tags.Contains("Quest Log"),"Preserve ambiguous Mobile and partial aliases");
            var filter=new Filter {scope="All"};
            string Matches()=>string.Concat(filter.Results(catalog,new Dictionary<string,long>()).Select(i=>i.Data.name).OrderBy(name=>name));
            filter.Cycle("Platforms","Quest");
            Expect(Matches()=="AB" && filter.states.ContainsKey("Platforms|Android"),"Quest filter maps to Android");
            filter.query="Quest";
            Expect(Matches()=="AB","Quest searches also find Android tags");
            filter.query="";
            filter.Cycle("Performance","PC · Good or better");
            Expect(Matches()=="A","PC rank uses only the recorded PC value");
            filter.Cycle("Performance","Android · Good or better");
            Expect(Matches()=="","PC and Android performance tags require both ranks");
            filter.Cycle("Performance","PC · Poor or better");
            Expect(Matches()=="B" && filter.states.Count==3,"Replacing a rank keeps other platform filters");
            filter.Cycle("Performance","Android · Good or better");
            Expect(Matches()=="A","Platform-specific rank exclusions stay independent");
            filter=Store.Parse<Filter>(Store.Json(new {platform="Android / Quest",states=new Dictionary<string,int>{
                ["Performance|Good or better"]=1,["Custom|Quest"]=1,["Platforms|Android / Quest"]=-1}}));
            filter.Restore(false);
            Expect(filter.states.Count==2 && filter.states["Performance|Android · Good or better"]==1 && filter.states["Platforms|Android"]==-1,
                "Legacy performance and Quest filters migrate with exclusion priority");
            filter.Remove("Platforms|Android");
            filter=Store.Parse<Filter>(Store.Json(filter));
            filter.Restore(false);
            Expect(Matches()=="B","Migrated platform rank survives another reload");
        }

        static void CheckDropdowns()
        {
            Expect(Metadata.Editable.All(field=>!string.IsNullOrWhiteSpace(ProductLayout.StoreExample(field))) &&
                ProductLayout.StoreExample("Variants")!=ProductLayout.Example("Variants"),
                "Store field hints distinguish listing options from dependency scope");
            Expect(new[]{"Added","Purchased","Released","Updated","Release date"}.All(label=>ProductLayout.Example(label)=="YYYY-MM-DD") &&
                ProductLayout.Example("Title")!=ProductLayout.Example("Sort Title") &&
                ProductLayout.Example("Version range")==">=1.5 <2","Product hints distinguish dates, title overrides and version ranges");
            var map=TagMap.Default;
            Expect(ProductLayout.OptionLabel(map.Display(map.Key("")))=="Unknown" &&
                ProductLayout.OptionLabel(map.Display(map.Key("Quest")))=="Android" &&
                ProductLayout.OptionLabel("  ","Avatars (Default)")=="Avatars (Default)" &&
                ProductLayout.OptionLabel("A/B & C")=="A∕B ＆ C","Popup labels preserve aliases, defaults and literal menu punctuation");
            var settings=new Settings {language="",roots=new List<Root>{new Root {category="",compatibility=" "}}};
            settings.Validate();
            var filter=new Filter {scope="",sort=" "};
            filter.Restore(false);
            Expect(settings.language=="Auto" && settings.roots[0].category=="Miscellaneous" &&
                settings.roots[0].compatibility=="Unknown" && filter.scope=="Auto" && filter.sort=="Newest first",
                "Legacy empty settings and browser selections recover their defaults");
            var d=new Product {license="",rankPC=" ",rankIOS="",rankAndroid="Good"};
            d.relations.Add(new Relation {kind="",id="other"});
            d.packages.Add(new Variant());
            d.Validate();
            Expect(d.license=="Auto" && d.rankPC=="Unknown" && d.rankIOS=="Unknown" && d.rankAndroid=="Good" &&
                d.relations.Single().kind=="Compatible With" && d.packages[0].platform=="" && d.publicUploads=="",
                "Blank required choices recover defaults without setting optional fields");
        }

        static void CheckGrouping(string dir)
        {
            var scan=new Scan();
            Part Add(string name,string creator,string parent=null)
            {
                var part=new Part {data=new Product {name=name,creators=creator,file=Path.Combine(dir,Guid.NewGuid()+".assetinfo")},parent=parent};
                scan.parts.Add(part);
                return part;
            }
            var inherited=new Part {data=new Product(),category="Avatars",compatibility="Avatars only"};
            Expect(inherited.DefaultCategory==inherited.Category && Words.Caption(inherited.DefaultCompatibility)=="Avatar SDK" &&
                inherited.data.category=="" && inherited.data.compatibility=="","Category and SDK defaults match the card without creating overrides");
            inherited.data.category="Tools";
            inherited.data.compatibility="Universal";
            Expect(inherited.DefaultCategory=="Avatars" && inherited.Category=="Tools" && inherited.Compatibility=="Universal",
                "Explicit classifications preserve the original defaults");
            var suit=Add("Fashion Suit","Process of Elimination");
            suit.data.matchName="fashion";
            var felix=Add("FashionSuit - Felix","P.0.E");
            suit.data.merged.Add(felix.data.id);
            var suit2=Add("Fashion  Suit","Process Of Elimination");
            var canine=Add("Canine","Studio");
            suit2.data.merged.Add(canine.data.id);
            var alias=Add("Fashion","Process of Elimination");
            var duplicate=Add("Fashion Suit","Process of Elimination");
            var test=new Catalog();
            test.Build(scan);
            Expect(test.items.Count==1 && test.items.Single().parts.Count==6 &&
                scan.parts.All(p=>test.Find(p.data.id)==test.items.Single()),"Matching title keeps exact title, both manual groups and aliases together");
            suit.data.keepSeparate=true;
            test.Build(scan);
            var filter=new Filter();
            var candidate=test.Find(suit2.data.id);
            Expect(test.MergeChoices(suit.data,filter).Contains(candidate) && candidate.parts.Count==3 &&
                !test.MergeChoices(suit.data,filter).Contains(test.Find(suit.data.id)),
                "Picker offers same-title groups and excludes current listing");
            var draft=Store.Copy(suit.data);
            test.MergeInto(draft,candidate.Data.id,filter);
            Expect(!test.MergeChoices(draft,filter).Contains(candidate) && draft.merged.Count==3,
                "Selected group contributes all independent roots once");
            suit.data=draft;
            scan.parts.Reverse();
            test.Build(scan);
            Expect(test.Find(suit.data.id).parts.Count==5 && test.Find(canine.data.id).Data==draft &&
                test.Find(alias.data.id).Data==alias.data,"Manual merge survives rebuild and respects automatic opt-out");
            draft.merged.Remove(suit2.data.id);
            test.Build(scan);
            Expect(test.Find(canine.data.id).Data==suit2.data,"Detaching a nested group restores its members");
            scan.parts.Clear();
            var a=Add("Base A","Studio");
            var b=Add("Base B","Studio");
            var one=Add("Cape","Creator, Taylor",a.data.id);
            var two=Add("Cape","Creator",b.data.id);
            two.data.contributors.Add(new Credit {name="Robin",role="Rigging"});
            var other=Add("Cape","Someone else");
            var similar=Add("Cape Deluxe","Creator");
            var missing=Add("Cape","");
            var anonymous=Add("Cape","");
            var catalog=new Catalog();
            catalog.Build(scan);
            var item=catalog.Find(one.data.id);
            Expect(item.parts.Count==2 && catalog.Find(two.data.id)==item && item.automatic.Count==1,"same title and main creator groups automatically");
            Expect(catalog.Find(other.data.id)!=item && catalog.Find(similar.data.id)!=item &&
                catalog.Find(missing.data.id)!=catalog.Find(anonymous.data.id),"different and unknown creators remain separate");
            Expect(item.CreditLine.Contains("Taylor") && item.search.Contains("Robin") && item.search.Contains("Rigging"),"legacy and structured contributor credits");
            Expect(catalog.Find(a.data.id).incoming.Single()==item && catalog.Find(b.data.id).incoming.Single()==item,"merged product linked under both bases");
            two.data.keepSeparate=true;
            catalog.Build(scan);
            Expect(catalog.Find(one.data.id)!=catalog.Find(two.data.id),"automatic merge opt-out");
            two.data.keepSeparate=false;
            two.data.tags="NSFW";
            catalog.Build(scan);
            var f=new Filter {query="Robin"};
            int Results()=>f.Results(catalog,new Dictionary<string,long>()).Count();
            Expect(Results()==0 && !f.Allowed(catalog.Find(one.data.id)),"one flagged variant hides the entire group");
            Expect(Filter.Warnings.Select(f.WarningState).SequenceEqual(new[]{-1,0,-1,0,-1}),
                "NSFW, Suggestive and Violent default to negative, Epileptic and Horror to neutral");
            f.Cycle(Filter.Content,Filter.Adult);
            f.Remove(Filter.AdultKey);
            Expect(!f.ShowAdult && Results()==0,"Unconfirmed NSFW cannot be enabled by cycling or removing a chip");
            f.Restore(true); f.Cycle(Filter.Content,Filter.Adult);
            f.query="";
            Expect(f.ShowAdult && f.WarningState(Filter.Adult)==0 && Results()==catalog.items.Count,
                "Neutral NSFW shows ordinary and flagged listings together");
            f.Cycle(Filter.Content,Filter.Adult);
            Expect(f.WarningState(Filter.Adult)==1 && Results()==1,"Positive NSFW shows only matching listings");
            var restored=Store.Parse<Filter>(Store.Json(f));
            restored.Restore(false);
            Expect(!restored.ShowAdult && restored.WarningState(Filter.Adult)==-1,"New session resets positive NSFW");
            f.Remove(Filter.AdultKey);
            Expect(Results()==catalog.items.Count && f.adultConfirmed,"Removing positive warning chip restores neutral");
            var sameSession=Store.Parse<Filter>(Store.Json(f));
            sameSession.Restore(true);
            Expect(sameSession.ShowAdult && sameSession.WarningState(Filter.Adult)==0,"Neutral NSFW survives reload within a confirmed session");
            sameSession.Restore(false);
            Expect(!sameSession.ShowAdult,"Neutral NSFW resets for a new session");
            var warnings=Filter.Groups(new Settings {tags="epileptic, Horror, Violent, Suggestive, NSFW, Handmade"});
            Expect(warnings[Filter.Content].Length==5 && warnings["Custom"].SequenceEqual(new[]{"Handmade"}),
                "Content warnings appear once outside custom tags");
            var saved=new Filter {adultOnly=true};
            saved.states["Content|NSFW"]=1;
            saved.Restore(true);
            Expect(saved.WarningState(Filter.Adult)==1 && saved.states.Count==0,"Legacy NSFW opt-in and Only migrate together");
            saved.Restore(false);
            Expect(!saved.ShowAdult && saved.states.Count==0,"New session clears migrated NSFW state");
            var previous=new Filter();
            previous.states[Filter.AdultKey]=1;
            previous.states["Only|Horror"]=1;
            previous.states["Content Warnings|Suggestive"]=1;
            previous.states["Content Warnings|Epileptic"]=-1;
            previous.Restore(true);
            Expect(previous.states.Count==0 && Filter.Warnings.Select(previous.WarningState).SequenceEqual(new[]{0,-1,0,1,-1}),
                "Migrates old visibility and Only buttons to independent warning states");
            f=new Filter {query="Robin"};
            two.data.tags="horror, Epileptic";
            catalog.Build(scan);
            var flagged=catalog.Find(one.data.id);
            Expect(Results()==1 && flagged.Flashing && !flagged.Sensitive && flagged.Obscure(new Settings()),
                "Horror and flashing warnings show by default with blur and static previews");
            Expect(!flagged.Obscure(new Settings {blurWarnings=false}),"Other warning blur has an independent switch");
            f.Cycle(Filter.Content,"Horror");
            Expect(Results()==1 && f.WarningState("Horror")==1,"Neutral warning cycles to positive");
            f.Cycle(Filter.Content,"Horror");
            Expect(Results()==0 && !f.Allowed(flagged),"Disabling a visible warning hides the entire merged listing");
            f.Remove(Filter.Content+"|Horror");
            two.data.tags="Suggestive, Horror";
            one.defaults="Violent";
            catalog.Build(scan);
            Expect(Results()==0,"Suggestive and violent warnings are opt-in");
            f.Cycle(Filter.Content,"Suggestive");
            Expect(Results()==0,"An inherited warning still blocks an otherwise enabled product");
            f.Cycle(Filter.Content,"Violent");
            Expect(Results()==1 && !f.ShowAdult,"Enabling both warnings does not unlock 18+ products");
            f.Cycle(Filter.Content,"Horror");
            f.query="";
            Expect(Results()==1 && f.Allowed(catalog.Find(a.data.id)),"Positive warning filters results without blocking navigation");
            other.data.tags="Epileptic";
            catalog.Build(scan);
            f.Cycle(Filter.Content,Filter.Flashing);
            Expect(Results()==2,"Multiple positive warnings match either warning");
            f.Cycle(Filter.Content,"Horror");
            f.Cycle(Filter.Content,"Suggestive");
            Expect(Results()==1,"Negative warnings override positive matches");
            f.Cycle(Filter.Content,"Horror");
            Expect(Results()==2 && f.WarningState("Horror")==0,"Negative warning returns to neutral");
            other.data.tags="";
            one.data.suppressed="violent";
            catalog.Build(scan);
            Expect(!catalog.Find(one.data.id).warnings.Contains("Violent"),"Inherited warnings respect local suppression");
            one.defaults=one.data.suppressed="";
            two.data.tags="NSFW";
            f=new Filter();
            f.Cycle("Product type","Worlds"); f.Cycle("Product type","Avatars"); f.Remove("Product type|Worlds");
            Expect(f.states.Count==1 && f.states.ContainsKey("Product type|Avatars"),"chip removal leaves other filters intact");
            other.data.licenseType="VN3 License"; other.data.publicUploads="Public uploads denied";
            other.data.commercialUse="Commercial allowed"; other.data.category="Particles and effects";
            catalog.Build(scan);
            f=new Filter(); f.Cycle("License type","VN3 License"); f.Cycle("Commercial use","Commercial allowed");
            f.Cycle("Public uploads","Public uploads denied"); f.Cycle("Product type","Particles & effects");
            Expect(Results()==1,"license and permission facets plus legacy ampersand category");
            f.Cycle("Public uploads","Public uploads allowed");
            Expect(Results()==0 && !f.states.ContainsKey("Public uploads|Public uploads denied"),"public upload choices are exclusive");
        }
        static void CheckRealVariants(string[] paths)
        {
            var scan=new Scan();
            foreach (string file in paths)
            {
                var part=new Part {data=Store.Load<Product>(file)};
                var parent=Directory.GetParent(part.Folder).FullName;
                string parentFile=Directory.GetFiles(parent,"*.assetinfo").Single();
                var avatar=new Part {data=Store.Load<Product>(parentFile),category="Avatars"};
                part.parent=avatar.data.id;
                foreach (var p in part.data.inventory)
                {
                    var path=part.Resolve(p.path);
                    if (File.Exists(path)) part.packages.Add(new Package {owner=part,path=path,info=new Variant {path=p.path}});
                }
                scan.parts.Add(avatar); scan.parts.Add(part);
            }
            var catalog=new Catalog();
            catalog.Build(scan);
            var merged=catalog.Find(scan.parts[1].data.id);
            Expect(merged.Sensitive && merged.parts.Count==paths.Length && merged.packages.Count==paths.Length,
                "one restricted listing with "+paths.Length+" actual package variants");
            Expect(merged.relations.Count==paths.Length && scan.parts.Where(p=>p.Category=="Avatars").All(p=>
                catalog.Find(p.data.id).incoming.Single()==merged),"all actual avatar bases retain the same listing");
        }
        static void CheckExporter(string dir)
        {
            string fixture=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Examples");
            if (!Directory.Exists(fixture)) return;
            var root=Directory.CreateDirectory(Path.Combine(dir,"Exports")).FullName;
            var folder=Directory.CreateDirectory(Path.Combine(root,"[Rycia] Sombre")).FullName;
            string F(string s)=>Path.Combine(folder,"Sombre "+s);
            foreach (string version in new[]{"v0","v1","v2","v10","v11"}) File.WriteAllText(F(version+".unitypackage"),"");
            string report=File.ReadAllText(Path.Combine(fixture,"ExampleAvatar v1 Dependencies.txt")).Replace("ExampleAvatar","Sombre");
            File.WriteAllText(F("v1 Dependencies.txt"),report);
            File.Copy(Path.Combine(fixture,"ExampleAvatar v1.alcomrepositories"),F("v1.alcomrepositories"));
            File.WriteAllText(F("v10 Dependencies.txt"),report.Replace("Sombre v1","Sombre v10").Replace("1.1544.0","1.1600.0"));
            var config=new Settings {roots=new List<Root>{new Root {path=root}}};
            var catalog=new Catalog();
            Part Refresh()
            {
                var scan=new Scanner(config,new List<Part>(),default,_=>{},indexFile:Path.Combine(dir,"export-index")).Run();
                catalog.Build(scan);
                return scan.parts.Single();
            }
            var part=Refresh();
            PackageRequirements For(string version)=>part.packages.Single(p=>p.info.version==version).requirements;
            Expect(For("1").guide.entries.Count==6 && For("1").guide.entries.Count(d=>d.optional)==2 && For("1").list.listedRepos.Count==3 &&
                For("1").guide.repos.Count==4 && For("1").guide.prerelease && For("1").guide.unity!="" && For("1").guide.exported!="",
                "Read both real Package Exporter examples including metadata, optional dependencies and built-in sources");
            Expect(For("0").guide==null && For("2").guide==For("1").guide && For("11").guide==For("10").guide &&
                For("11").dependencies.Any(d=>d.range==">=1.1600.0") && For("11").list==null,"Use nearest previous version numerically without borrowing future guides");
            catalog.registry["com.poiyomi.toon"]="9.0";
            Expect(catalog.Check(For("1").dependencies[0])=="Satisfied" && Versions.Check("3.11.0-beta.10",">=3.11.0-beta.3")=="Satisfied" &&
                Versions.Check("3.11.0-beta.2",">=3.11.0-beta.3")=="Incompatible version" && Versions.Check("3.11.0",">=3.11.0-beta.3")=="Satisfied",
                "Exporter alternatives use independent versions and prereleases compare numerically");
            part.data.versionRules.Add(new VersionRules {version="2",removed=new List<string>{"com.vrcfury.vrcfury"},
                added=new List<Dependency>{new Dependency{package="com.example.local"}}});
            part.data.purchases.Add(new Purchase {gift=true,note="Commission",tier="Commercial"});
            Store.Save(part.data);
            part=Refresh();
            Expect(For("2").dependencies.Any(d=>d.package=="com.example.local") && !For("2").dependencies.Any(d=>d.package=="com.vrcfury.vrcfury") &&
                For("1").dependencies.Any(d=>d.package=="com.vrcfury.vrcfury") && For("10").rules==null,"Release additions and removals survive rescan independently");
            Expect(part.data.purchases.Single().gift && part.data.purchases.Single().tier=="Commercial" &&
                part.data.purchases.Single().note=="Commission","Purchase details round-trip");
            File.WriteAllText(Path.Combine(root,"settings.json"),"{\"userRepos\":[{\"url\":\"https://vcc.vrcfury.com/\"}]}");
            var repos=RepoStatus.Read(root);
            Expect(repos.Describe("https://vcc.vrcfury.com")=="Configured" && repos.Describe("https://example.com/vpm")=="Not configured" &&
                catalog.Check(new Dependency{package="com.vrcfury.vrcfury"})=="Missing","VCC source availability is independent of project package presence");
            var solo=Directory.CreateDirectory(Path.Combine(root,"[Creator] Single")).FullName;
            File.WriteAllText(Path.Combine(solo,"Single v1.alcomrepositories"),"https://example.org/repo.json\nhttps://example.org/repo.json\n");
            foreach (string version in new[]{"1","2"}) File.WriteAllText(Path.Combine(solo,"Single v"+version+".unitypackage"),"");
            var scanned=new Scanner(config,new List<Part>(),default,_=>{},indexFile:Path.Combine(dir,"export-index")).Run();
            catalog.Build(scanned);
            var single=scanned.parts.Single(p=>p.data.name=="Single");
            var next=single.packages.Single(p=>p.info.version=="2");
            Expect(next.requirements.list.listedRepos.Count==1 && next.requirements.dependencies.Count==0,
                "Repository list alone shows sources without inventing installed packages");
            var earlier=single.packages.Single(p=>p.info.version=="1").info;
            earlier.dependencies.Add(new Dependency {package="com.example.test"});
            single.data.packages.Add(earlier);
            var inherited=PackageRequirements.Resolve(single,next.info,single.data);
            Expect(inherited.prior==earlier && inherited.dependencies.Single().package=="com.example.test","Inherit previous manual file dependencies");
            earlier.platform="Quest";
            next.info.platform="Android";
            Expect(PackageRequirements.Resolve(single,next.info,single.data).prior==earlier,"Platform aliases inherit dependencies across releases");
            next.info.variant="Quest";
            Expect(PackageRequirements.Resolve(single,next.info,single.data).prior==null,"Keep unrelated package variants separate");
        }
        static void CheckFreshProfile(string dir)
        {
            var profile=Path.Combine(dir,"Profile");
            var config=new Settings { file=Store.ResolveConfig(profile) };
            Store.Save(config);
            Expect(Store.Load<Settings>(config.file).roots.Count==0 && Path.GetDirectoryName(config.file)==profile,"Fresh profile starts with no library paths");
            var other=Directory.CreateDirectory(Path.Combine(dir,"OtherProfile")).FullName;
            File.WriteAllText(Path.Combine(other,"config-path.txt"),config.file);
            Expect(Store.ResolveConfig(other)==config.file,"Existing profile retains its config location");

            string root=Path.Combine(dir,"EmptyTest"), product=Path.Combine(root,"[Creator] Package");
            Directory.CreateDirectory(product);
            config.roots.Add(new Root {path=root});
            var previous=new List<Part>();
            List<Part> ScanNow() => previous=new Scanner(config,previous,default,_=>{},indexFile:Path.Combine(dir,"empty-index")).Run().parts;
            Expect(ScanNow().Count==0 && !Directory.EnumerateFiles(product).Any(),"Empty product folder stays empty");
            string nested=Directory.CreateDirectory(Path.Combine(product,"Content")).FullName;
            Expect(ScanNow().Count==0,"Empty subfolders do not create a product");
            var path=Path.Combine(nested,"guide.txt");
            File.WriteAllText(path,"Guide");
            var first=ScanNow().Single().data;
            File.Delete(path);
            Expect(ScanNow().Count==0 && File.Exists(first.file),"Sidecar alone stays off the shelf without losing metadata");
            File.WriteAllText(path,"Updated guide");
            Expect(ScanNow().Single().data.id==first.id,"Repopulated folder retains product identity");
            File.Delete(path);
            File.Delete(first.file);
            Expect(ScanNow().Count==0,"Previous catalog cannot resurrect an empty directory");
        }
        static void CheckListings(string dir)
        {
            var root=Directory.CreateDirectory(Path.Combine(dir,"listings")).FullName;
            var folder=Directory.CreateDirectory(Path.Combine(root,"[Creator] Base")).FullName;
            var nested=Directory.CreateDirectory(Path.Combine(folder,"downloads","ft")).FullName;
            var config=new Settings {roots=new List<Root>{new Root {path=root,category="Avatars"}}};
            Scan ScanNow()=>new Scanner(config,new List<Part>(),default,_=>{},indexFile:Path.Combine(dir,"listing-index")).Run();
            File.WriteAllText(Path.Combine(folder,"Main.unitypackage"),"abc");
            File.WriteAllText(Path.Combine(nested,"FT.unitypackage"),"def");
            File.WriteAllText(Path.Combine(folder,"hidden.ICO"),"ignored");
            File.WriteAllText(Path.Combine(folder,"desktop.ini"),"[.ShellClassInfo]");
            var basePart=ScanNow().parts.Single();
            var d=basePart.data;
            var cover=Path.Combine(folder,"cover.png");
            d.thumbnail="hidden.ICO"; d.images.Add(d.thumbnail); d.hidden.Add("Other.ico");
            d.links.Add(new Link {url="https://jinxxy.com/Shop/Item?private=123"});
            d.keys.Add(new Key { value="private" });
            d.packages=basePart.packages.Select(p=>p.info).ToList();
            var path=basePart.Rel(Path.Combine(nested,"FT.unitypackage"));
            var child=ListingTools.Split(d,new HashSet<string>(Words.CI){path},"Tracking",basePart.Category);
            Expect(child.links.Count+child.keys.Count==0 && child.inventory.Count==1 && child.keepSeparate,"Split retains package settings without private or product-specific records");
            d.packages.RemoveAll(v=>v.path==path); d.inventory.RemoveAll(v=>v.path==path);
            Store.Save(d); Store.Save(child);
            var scan=ScanNow();
            var extra=scan.parts.Single(p=>p.data.id==child.id);
            var main=scan.parts.Single(p=>p.data.id==d.id);
            Expect(extra.packages.Single().info.path==path && main.packages.Count==1 && extra.parent==d.id,"Nested package split has exclusive ownership and parent");
            var clean=Store.Load<Product>(d.file);
            Expect(clean.thumbnail=="" && clean.images.Count+clean.hidden.Count+main.images.Count==0 && !main.files.Any(Images.Icon),"Old ICO references removed on disk and invisible in library");
            File.WriteAllBytes(cover,new byte[]{1});
            main.images.Add(cover);
            var cat=new Catalog(); cat.Build(scan);
            Expect(cat.Find(child.id).Placeholder(cat)==cover,"Media-free child uses its only avatar as a placeholder");
            extra.images.Add(cover);
            extra.data.hidden.Add(extra.Rel(cover)); cat.Build(scan);
            Expect(cat.Find(child.id).Placeholder(cat)==cover,"Hidden-only gallery still shows the base placeholder");
            extra.images.Clear(); extra.data.hidden.Clear();
            var aliases=new Settings();
            Expect(aliases.blurAdult && aliases.creatorAliases.Count==0,"Fresh profiles blur NSFW and start without creator aliases");
            aliases.creatorAliases.Add(new AliasRule {preferred="Studio",aliases="Alternate, Second"});
            aliases.creatorAliases.Add(new AliasRule {preferred="Other",aliases="Second"});
            Expect(aliases.Creator("second")=="Studio" && aliases.Creator("Unrelated")=="Unrelated","Creator rules are ordered and match whole names");
            var legacy=new List<Relation> {new() {kind="Associated",id=d.id},new(){kind="Related To",id=d.id},
                new() {kind="Add-on For",id=d.id},new(){id=d.id},new(){kind="Remaster Of",id=d.id},new(){kind="Material or Texture For",id=d.id}};
            Titles.Unique(legacy);
            Expect(legacy.Count==4 && legacy[1].kind=="Compatible With","Relationship migration keeps distinct remasters and materials");
            extra.data.relations.Add(new Relation {kind="Add-on For",id=d.id}); cat.Build(scan);
            Expect(cat.Find(child.id).relations.Count==1,"Explicit add-on replaces automatic parent without duplication");
            extra.data.relations.Add(new Relation {kind="Add-on For",id="another"}); cat.Build(scan);
            Expect(cat.Find(child.id).Placeholder(cat)==null,"Multiple bases suppress placeholder");
            var frame=Images.Gray(new byte[]{1,0,0,0,1,0,0,0,255,60,0,71});
            Expect(frame[8]==frame[9] && frame[9]==frame[10] && frame[11]==71,"Placeholder is gray and preserves opacity");
            var pixels=new byte[8+96*4];
            pixels[0]=96; pixels[4]=1;
            for (int x=0;x<96;x++)
            {
                pixels[8+x*4]=(byte)(x<48?255:0);
                pixels[9+x*4]=(byte)(x<48?0:255);
                pixels[11+x*4]=(byte)(x<48?255:0);
            }
            var soft=Images.Blur(pixels);
            Expect(Images.Valid(soft,96) && Enumerable.Range(0,96).Select(x=>soft[11+4*x]).Distinct().Count()>36,
                "Soft blur produces a gradual transition without blocky pixels");
            Expect(Enumerable.Range(0,96).All(x=>soft[9+x*4]==0 && (soft[11+x*4]==0 || soft[8+x*4]==255)),
                "Blur preserves transparency without bleeding hidden colors");
            var solid=new byte[]{1,0,0,0,1,0,0,0,90,50,30,182};
            Expect(Images.Blur(solid.ToArray()).SequenceEqual(solid),"Blur handles a one pixel image");
            var rows=ListingTools.Contributions(scan.parts,false,default,out _);
            Expect(rows.Count==1 && rows.Values.Single().Single()=="https://jinxxy.com/Shop/Item" && !Store.Json(rows).Contains("private"),"Export contains only hashes and canonical product URLs");
            main.packages.Single().info.omitFromExport=true;
            Expect(ListingTools.Contributions(scan.parts,false,default,out _).Count==0,"Omitted packages stay out of contributions");
            var gate=Path.Combine(dir,"gate");
            var now=DateTime.UtcNow;
            Expect(ListingTools.Reserve(gate,now) && !ListingTools.Reserve(gate,now.AddMinutes(59)) && ListingTools.Reserve(gate,now.AddHours(1)),"One-hour reservation persists between runs");
            var source=StoreLink.Read(d.links.Single());
            Metadata.Record(d,source.platform,source.url,new Dictionary<string,string>{{Metadata.Description,"Existing description"}});
            var result=new StoreResult();
            result.Add(Metadata.Description,"New store text"); result.Add("Name","Replacement"); result.Add("Updated","2026-12-01");
            ListingTools.RefreshMissing(d,source,result);
            ListingTools.RefreshMissing(d,source,result);
            Expect(d.description=="Existing description" && d.name=="Base" && d.updated=="2026-12-01" &&
                Metadata.Choices(d,Metadata.Description).Count()==2,"Bulk refresh keeps current text and imports alternate descriptions only once");
        }

        static void CheckPackageLinks(string dir)
        {
            string root=Path.Combine(dir,"loose-models");
            foreach (var folder in new[]{"Model A","Model B","Textures"})
            {
                var path=Directory.CreateDirectory(Path.Combine(root,folder)).FullName;
                bool png=folder=="Textures";
                File.WriteAllText(Path.Combine(path,png?"one.png":"model.fbx"),folder);
                File.WriteAllText(Path.Combine(path,png?"two.png":"poi_Toon_9.unitypackage"),"shared");
            }
            var config=new Settings();
            config.roots.Add(new Root {path=root});
            var loose=new Scanner(config,new List<Part>(),default,_=>{},indexFile:Path.Combine(dir,"loose-index")).Run();
            var files=loose.parts.SelectMany(PackageLinks.LookupFiles).ToArray();
            Expect(files.Length==3 && files.Count(f=>f.path.EndsWith(".fbx"))==2 && files.Single(f=>f.members!=null).members.Length==2 &&
                files.Select(f=>PackageLinks.Digest(f,default)).Distinct().Count()==3,"Loose model folders ignore shared shaders and PNG sets use one key");
            var bundle=new Part {data=new Product {name="Outfit"}};
            foreach (var name in new[]{"SHADER_poi_Toon_7.3.50","PoiToonShader5.6.2","PoiyomiToon7.3.050","lilToon_1.4.0",
                "1_Mochies.Unity.Shaders.v1.46.Free","3_com.mmmaellon.smartobjectsync-2.5.0","UnlitWF_20231106","Final_IK_v1.9_Stub"})
                bundle.packages.Add(new Package {owner=bundle,path=name+".unitypackage",sha256="dependency"});
            Expect(PackageLinks.LookupFiles(bundle).Count()==bundle.packages.Count,"Dependency-only releases remain eligible");
            var primary=new Package {owner=bundle,path="Outfit for Poiyomi.unitypackage",sha256="outfit"};
            bundle.packages.Add(primary);
            Expect(PackageLinks.LookupFiles(bundle).Single()==primary && PackageLinks.Identity(bundle)=="",
                "Mixed listings ignore bundled dependencies for store links and automatic grouping");
            string index=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"package-links");
            if (Directory.Exists(index))
            {
                var records=Directory.GetFiles(index,"*.json").ToDictionary(f=>Path.GetFileNameWithoutExtension(f),
                    f=>PackageLinks.Parse(Path.GetFileNameWithoutExtension(f),File.ReadAllText(f)));
                var prefixes=records.Keys.Select(k=>k.Substring(0,12)).Distinct().OrderBy(k=>k,StringComparer.Ordinal);
                Expect(records.Count>0 && prefixes.SequenceEqual(File.ReadAllLines(Path.Combine(index,"prefixes.txt"))),
                    "Repository hash index covers every canonical product file");
                Expect(records.All(pair=>pair.Value.linkedHashes.Length==0) &&
                    records.SelectMany(pair=>pair.Value.links.Where(url=>url!=RyciaShop.FuralityPortal).Select(url=>(url,group:pair.Value.VersionKey(pair.Key))))
                    .GroupBy(x=>x.url).All(group=>group.Select(x=>x.group).Distinct().Count()==1),
                    "Common product pages share a synchronized identity without hash pointers");
            }
            var scan=new Scan();
            Package Make(string title,string body)
            {
                string path=Path.Combine(dir,title+".unitypackage");
                File.WriteAllBytes(path,Encoding.UTF8.GetBytes(body));
                var info=new FileInfo(path);
                var part=new Part { data=new Product { file=path+".assetinfo",name=title } };
                var p=new Package {path=path,owner=part,size=info.Length,stamp=info.LastWriteTimeUtc.Ticks,info=new Variant {path=info.Name}};
                p.sha256=PackageLinks.Digest(p,default,false,path+".cache");
                part.packages.Add(p); scan.parts.Add(part);
                return p;
            }
            var a=Make("First","abc"); var b=Make("Second","abc"); var c=Make("Third","xyz");
            Expect(a.sha256=="ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad" &&
                PackageLinks.Digest(a,default,false,a.path+".cache")==a.sha256,"SHA-256 of archive bytes and cached fingerprint");
            var cat=new Catalog();
            cat.Build(scan);
            Expect(cat.items.Count==2 && cat.Find(a.owner.data.id)==cat.Find(b.owner.data.id),"Identical hash groups preserve both IDs");
            Expect(cat.Find(a.owner.data.id).packages.Count==1 && a.owner.packages.Count+b.owner.packages.Count==2,
                "Identical packages display once while physical files remain editable");
            b.owner.data.keepSeparate=true; cat.Build(scan);
            Expect(cat.items.Count==3,"Manual opt-out wins over hash match");
            b.owner.data.keepSeparate=false;
            b.owner.packages.Add(c); cat.Build(scan);
            Expect(cat.items.Count==3,"A shared archive alone cannot combine different package sets");
            b.owner.packages.Remove(c);
            string url="https://jinxxy.com/Rycia/sombre";
            string[] links={url,"https://rycia-soulblight.net/shop/sombre"};
            string json=Store.Json(new {links});
            string second=Store.Json(new {links=links.Reverse().ToArray()});
            var calls=new List<string>();
            var stub=new StoreStub { send=req=>{
                var address=req.RequestUri.AbsoluteUri;
                calls.Add(address);
                if (req.Headers.Authorization!=null || req.Headers.Contains("x-api-key")) throw new Exception();
                if (address==PackageLinks.Address+"prefixes.txt") return a.sha256.Substring(0,12)+"\n"+c.sha256.Substring(0,12);
                if (address==PackageLinks.Address+a.sha256+".json") return json;
                if (address==PackageLinks.Address+c.sha256+".json") return second;
                throw new Exception();
            } };
            var db=PackageLinks.Load(true,default,stub);
            Expect(db.Resolve(new string('0',64),default,stub)==null && calls.Count==1,
                "No request for a private hash absent from the prefix index");
            var first=db.Resolve(a.sha256,default,stub);
            Expect(first!=null && first==db.Resolve(b.sha256,default,stub) && calls.Count==2 && db.Count==1,
                "One hash file per match with in-memory reuse and no linked downloads");
            a.versionGroup=b.versionGroup=first.VersionKey(a.sha256);
            c.versionGroup=db.Resolve(c.sha256,default,stub).VersionKey(c.sha256);
            cat.Build(scan);
            Expect(cat.items.Count==1 && cat.items[0].parts.Count==3 && calls.Count==3,
                "Common store links group different hashes and preserve separate locations");
            c.owner.data.keepSeparate=true; cat.Build(scan);
            Expect(cat.items.Count==2,"Manual separation wins over linked versions");
            var d=new Product();
            d.links.Add(new Link {type="Documentation",url="https://example.com/help"});
            Expect(db.Append(d,new[]{a.sha256,b.sha256},true)==2 && d.links.Count==3 &&
                StoreLink.InferredStores(d).Contains("https://jinxxy.com/rycia"),"Automatic lookup preserves documentation and derives creator pages");
            d.links.RemoveAt(2);
            d.links[1].url="jinxxy.com/rycia/sombre/?utm_medium=test";
            Expect(db.Append(d,new[]{a.sha256},true)==0 && db.Append(d,new[]{a.sha256},false)==1 &&
                db.Append(d,new[]{a.sha256},false)==0 && d.links.Count==3,"Manual fetch appends only missing canonical product URLs");
            Expect(db.Append(new Product{skipAutoLinks=true},new[]{a.sha256},true)==0,"Remember explicitly removed product links");
            var fallback=PackageLinks.Load(true,default,new StoreStub {send=req=>null});
            Expect(fallback.stale && fallback.Count==0 && fallback.Resolve(a.sha256,default,stub)==null && calls.Count==3,
                "Offline index prevents per-hash requests");
            foreach (string bad in new[]{json.Replace(url,"https://example.com/download"),Store.Json(new {links,linkedHashes=new[]{a.sha256}}),
                Store.Json(new {links,linkedHashes=new[]{"../secret"}}),json.Replace(url,"https://jinxxy.com/Rycia/sombre?private=1")})
            {
                bool rejected=false;
                try { PackageLinks.Parse(a.sha256,bad); } catch (InvalidDataException) { rejected=true; }
                Expect(rejected,"Reject malformed hash links and noncanonical URLs");
            }
            var source=StoreLink.Read(d.links[1]);
            Metadata.Record(d,"Jinxxy",source.url,new Dictionary<string,string>{{Metadata.Description,"Keep this"}});
            var result=new StoreResult();
            result.Add("Product ID","12"); result.Add("Name","New name"); result.Add(Metadata.Description,"Replacement");
            PackageLinks.FillBlanks(d,source,result);
            Expect(d.name=="New name" && d.description=="Keep this" && d.storeFacts.Count==3 &&
                d.storeFacts.Single(f=>f.field==Metadata.Description).origins.Single().current,"Import fills blanks without invalidating tracked descriptions");
            File.AppendAllText(a.path,"extra");
            Expect(PackageLinks.Digest(a,default,false,a.path+".cache")==null,"Changed package cannot reuse cached hash");
        }

        static void CheckCatalogUpdates(string temp)
        {
            Expect(Titles.Sort("[FREE] [For VRChat] Halloween")=="Halloween" && Titles.Sort("(free) (For VRChat) Halloween")=="Halloween" &&
                Titles.Sort("2022 Summer Academy")=="Summer Academy, 2022" && Titles.Sort("A Hat In Time")=="Hat In Time, A" &&
                Titles.Sort("The Rusk")=="Rusk, The","Sort titles strip badges and move numbers and articles");
            Expect(Titles.Display("a vrChat and VRCFury",new Settings {capitalizeTitles=true,ampersandTitles=true})=="A VrChat & VRCFury","Title formatting preserves internal capitals");
            var dates=new Product();
            void Date(string store,string date,string link="")=>Metadata.Record(dates,store,store+link,new Dictionary<string,string>{{"Released",date}});
            Date("Jinxxy","2024-01-02"); Date("Rycia","2020-02-02"); Date("Gumroad","2025-03-03"); Date("Jinxxy","2024-01-02","2");
            Expect(dates.release=="2020-02-02","Release ties prefer earliest and one vote per store");
            Date("Gumroad","2024-01-02");
            Expect(dates.release=="2024-01-02","Agreement beats a single older date");
            Metadata.Select(dates,"Released",Metadata.Choices(dates,"Released").First(f=>f.value=="2020-02-02"));
            Date("BOOTH","2024-01-02");
            Expect(dates.release=="2020-02-02","Pin overrides release date voting");
            Metadata.Record(dates,"Rycia","shop",new Dictionary<string,string>{{"Description","Shop text"}});
            Metadata.Record(dates,"Jinxxy","store",new Dictionary<string,string>{{"Product ID","11"}});
            Expect(dates.description=="Shop text","Product ID alone never replaces available text");
            Metadata.Record(dates,"Jinxxy","store",new Dictionary<string,string>{{"Product ID","11"},{"Description","Jinxxy text"}});
            Expect(dates.description=="Jinxxy text","Jinxxy description wins when returned");
            Metadata.Record(dates,"Jinxxy","store",new Dictionary<string,string>{{"Product ID","11"}});
            Expect(dates.description=="Shop text" && Metadata.Choices(dates,"Description").Count()==2,"Absent remote description falls back without deleting history");
            var api=new StoreResult();
            api.Add("Images","https://public-files.gumroad.com/a.gif\nhttps://other.example/a.jpg\nhttps://public-files.gumroad.com/a.mp4");
            Expect(GalleryIndex.MediaUrls("Gumroad",api).Single()=="https://public-files.gumroad.com/a.gif" &&
                !GalleryIndex.MediaUrls("Jinxxy",api).Any(),"Preview host checks exclude unrelated domains and video downloads");
            var shop=RyciaShop.Parse(new RyciaShop.Card {slug="example",title="Coat",rating="safe"},
                "<main><img src='/logo.jpg'><img id=\"main-product-image\" src='/a b.jpg' data-default-image='/a.gif'><button class='gallery-thumbnail'><img src='/a b.jpg'></button><button class='gallery-thumbnail'><img src='https://external.example/a.png'></button><h1>Coat</h1></main>");
            Expect(GalleryIndex.MediaUrls("Rycia",shop).Distinct().Count()==2 && shop.values["Thumbnail"].EndsWith("a%20b.jpg"),"Shop gallery includes motion and excludes logos and third-party hosts");
            var path=Directory.CreateDirectory(Path.Combine(temp,"CatalogChecks")).FullName;
            var baseDir=Directory.CreateDirectory(Path.Combine(path,"[Komado] Rusk")).FullName;
            var coat=Directory.CreateDirectory(Path.Combine(baseDir,"[Winterpaw] Canine Strap's and Collar")).FullName;
            var future=Directory.CreateDirectory(Path.Combine(path,"[Test] Placeholder")).FullName;
            File.WriteAllText(Path.Combine(baseDir,"base.unitypackage"),"test");
            File.WriteAllText(Path.Combine(coat,"coat.unitypackage"),"test");
            File.WriteAllText(Path.Combine(coat,"privateedition.unitypackage"),"test");
            File.WriteAllText(Path.Combine(coat,"1.png"),"same original");
            File.WriteAllText(Path.Combine(coat,"2.png"),"same original");
            var settings=new Settings {roots=new List<Root>{new Root {path=path,category="Avatars"}}};
            Scan Read()=>new Scanner(settings,new List<Part>(),default,_=>{},indexFile:Path.Combine(temp,"cat-index")).Run();
            var scan=Read();
            Expect(scan.parts.Count==2 && scan.placeholders.Count==1,"Index two real products and one empty choice "+scan.parts.Count+" / "+scan.placeholders.Count+" "+string.Join(", ",scan.warnings.Keys));
            var addon=scan.parts.Single(p=>Words.CI.Equals(p.Folder,coat));
            Expect(addon.packages.Count==2,"Two package variants before filtering");
            var hidden=addon.packages.Single(p=>p.info.path=="privateedition.unitypackage");
            hidden.info.nsfw=true; hidden.status="Installed";
            hidden.info.platform="iOS";
            var regular=addon.packages.Single(p=>p!=hidden);
            regular.info.variant="Quest";
            addon.data.packages.Add(hidden.info);
            var pending=scan.placeholders.Single();
            addon.data.relations.Add(new Relation {kind="Edit For",id=pending.data.id});
            addon.data.relations.Add(new Relation {kind="Edit For",id=pending.data.id});
            Store.Save(addon.data);
            var catalog=new Catalog(); catalog.Build(scan);
            var item=catalog.Find(addon.data.id);
            var avatar=catalog.items.Single(i=>Words.CI.Equals(i.main.Folder,baseDir));
            Expect(new Filter().SidebarGroups(catalog,settings)[Filter.Content].SequenceEqual(new[]{"NSFW"}),
                "Sidebar offers NSFW for mixed listings with hidden packages");
            Expect(item.HasRestricted && !item.Sensitive && item.packages.Count==1 && !item.Present && !item.search.Contains("privateedition"),"Hidden NSFW variant leaves safe listing, search and installation independent");
            Expect(item.tags.Contains("Android") && !item.tags.Contains("iOS") && regular.info.variant=="Quest",
                "A Quest package variant supplies Android without leaking hidden platform tags");
            regular.info.platform="PC";
            item.Index(catalog);
            Expect(item.tags.Contains("PC") && !item.tags.Contains("Android"),"Explicit platform overrides shorthand variant");
            Expect(item.gallery.Count==1 && File.Exists(Path.Combine(coat,"2.png")),"Duplicate local images collapse without deleting either file");
            Expect(avatar.incoming.Single()==item && item.relations.Single(r=>r.id==avatar.Data.id).kind=="Compatible With","Nested add-on has automatic base relationship");
            Expect(Titles.Matches(avatar.pickerSearch,Titles.Tokens("rusk komado")) && Titles.Matches(item.pickerSearch,Titles.Tokens("winterpaw canine straps & collar")) &&
                Titles.Matches(Titles.Search("Straps & Collar"),Titles.Tokens("strap’s and collar")),"Picker matches creator and product, apostrophes and ampersands");
            Expect(catalog.items.Count==2 && catalog.Find(pending.data.id)==null && addon.data.relations.Count==1 && Directory.GetFiles(future).Length==0,"Empty folder relationship stays off shelf and duplicate links collapse");
            catalog.Build(scan,settings,true);
            Expect(catalog.Find(addon.data.id).packages.Count==2 && catalog.Find(addon.data.id).Present,"Opting in restores restricted package and installation");
            var restrictedFilter=new Filter {adultConfirmed=true};
            restrictedFilter.Cycle(Filter.Content,Filter.Adult);
            restrictedFilter.Cycle(Filter.Content,Filter.Adult);
            Expect(restrictedFilter.Results(catalog,new Dictionary<string,long>()).Single()==catalog.Find(addon.data.id),
                "Positive NSFW includes listings with a restricted variant");
            File.WriteAllText(Path.Combine(future,"new.unitypackage"),"sample");
            catalog.Build(Read());
            Expect(catalog.Find(pending.data.id).incoming.Single().Data.id==addon.data.id,"Placeholder relationship activates when files arrive");
            string plain=Directory.CreateDirectory(Path.Combine(path,"Future plain folder")).FullName;
            var record=Store.Load<Product>(addon.data.file);
            string key=Read().placeholders.Single().data.id;
            record.relations.Add(new Relation {kind="Add-on For",id=key});
            Store.Save(record);
            File.WriteAllText(Path.Combine(plain,"example.prefab"),"test");
            catalog.Build(Read());
            Expect(catalog.Find(key).incoming.Single().Data.id==record.id,"An empty plain folder can activate from a loose prefab");
        }

        static void CheckShopGallery()
        {
            using var client=new StoreClient(new Settings());
            var link=StoreLink.Read(new Link {url="rycia-soulblight.net/shop/sombre/"});
            var result=client.Fetch(link,default).GetAwaiter().GetResult();
            if (result.error!="") throw new Exception(result.error);
            var urls=GalleryIndex.MediaUrls(link.platform,result).Distinct().ToArray();
            Expect(urls.Length>0 && urls.All(u=>new Uri(u).Host==RyciaShop.Host),"Public Sombre gallery on shop host");
            var limits=new Limits();
            int count=0;
            foreach (string url in urls)
            {
                try
                {
                    var image=GalleryDownload.Fetch(url,limits,default);
                    if (Images.Valid(image.preview,96)) count++;
                    Console.WriteLine(Path.GetExtension(image.name)+" "+image.bytes.Length+" bytes");
                }
                catch (Exception ex) { Console.WriteLine("Unavailable "+Path.GetExtension(url)+" "+ex.Message); }
            }
            Expect(count==urls.Length,"Decode "+count+" of "+urls.Length+" store previews without importing assets");
        }
        public static void Main(string[] args)
        {
            if (args.Length==1 && args[0]=="--live-gallery") { CheckShopGallery(); return; }
            var dir=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"Toolbox-"+Guid.NewGuid().ToString("N"))).FullName;
            CheckFreshProfile(dir);
            CheckCatalogUpdates(dir);
            CheckPackageLinks(dir);
            CheckListings(dir);
            CheckDetection(dir);
            CheckExporter(dir);
            CheckStores(dir);
            CheckPurchaseFiles(dir);
            CheckSidebar(dir);
            CheckPlatformTags(dir);
            CheckTagRules(dir);
            CheckStoreLinks(dir);
            CheckVisibilityAndTitles(dir);
            CheckStorePage(dir);
            CheckKaycee();
            CheckPatreonAndRedSim(dir);
            Expect(new Settings().capitalizeTitles && new Settings().ampersandTitles &&
                !Store.Parse<Settings>("{\"capitalizeTitles\":false}").capitalizeTitles,"New title defaults preserve explicit settings");
            Expect(ToolboxLanguage.Translate("Save",ToolboxLanguage.Resolve("Auto","ja"))=="保存" &&
                ToolboxLanguage.Translate("Save",ToolboxLanguage.Resolve("de","ko"))=="Speichern" &&
                ToolboxLanguage.Resolve("Auto","xx")==0,"Language detection, override and fallback");
            foreach (var market in new[]{"allvrc.com/products/tee-1234","nexyy.com/fox/tee"})
            {
                var listing=StoreLink.Read(new Link {url=market});
                using var store=new StoreClient(new Settings(),new StoreStub {send=request=>
                    request.RequestUri.AbsoluteUri=="https://"+market && request.Headers.Authorization==null?
                    "<meta property='og:title' content='Tee'><meta property='og:description' content='Clothing'>":null});
                var result=store.Fetch(listing,default).GetAwaiter().GetResult();
                Expect(listing.Directory && result.error=="" && result.values["Name"]=="Tee" &&
                    result.values[Metadata.Description]=="Clothing","Public listing metadata "+market);
            }
            Expect(StoreLink.Read(new Link {url="nexyy.com/api/secret"})==null &&
                StoreLink.Read(new Link {url="allvrc.com/creators/test"})==null,"Reject directory non-product routes");
            var chat=StoreLink.Read(new Link {url="discord.com/channels/123456789012345678/123456789012345679/123456789012345680"});
            Expect(chat.ReferenceOnly && chat.platform=="Discord" && StoreLink.Read(new Link {url="discord.com/channels/@me/123"})==null,
                "Discord server message reference only");
            var placeholder=new Product {thumbnail="https://jinxxy.com/images/hexagon.svg"};
            placeholder.images.Add(placeholder.thumbnail+"?a");
            Expect(placeholder.RemoveIcons() && placeholder.thumbnail=="" && placeholder.images.Count==0,"Strip Jinxxy placeholder media");
            var framing=new ImageCrop {path="a.png",zoom=2,x=1,y=-1};
            var region=framing.Region(.5f);
            Expect(region.x==.75f && region.y==.5f && region.w==.25f && region.h==.5f,"Crop clamps and pans inside source image");
            var productWithCovers=new Product {file=Path.Combine(dir,"covers.assetinfo"),thumbnail="a.png",covers=new List<string>{"b.png"},crops=new List<ImageCrop>{framing}};
            var photoPart=new Part {data=Store.Copy(productWithCovers)};
            photoPart.images.AddRange(new[]{photoPart.Resolve("a.png"),photoPart.Resolve("b.png")});
            var photoItem=new Listing {main=photoPart,parts=new List<Part>{photoPart}};
            photoItem.Combine();
            var rng=new Random(42);
            photoItem.RotateCover(rng);
            var initialCover=photoItem.PreferredImage;
            photoItem.RotateCover(rng);
            Expect(initialCover!=photoItem.PreferredImage && photoItem.Crop(photoPart.images[0]).zoom==2,"Cover rotation and persistent framing");
            photoPart.data.hidden.Add("b.png");
            photoPart.data.crops[0].enabled=false;
            photoItem.Combine();
            photoItem.RotateCover(rng);
            Expect(photoItem.PreferredImage==photoPart.images[0] && photoItem.Crop(photoPart.images[0])==null &&
                photoPart.data.crops[0].zoom==2,"Hidden covers excluded and inactive crops retained");
            Expect(Words.Definitions("Maned_Wolf's-lady, Dragon, DRAGON, , ---",true)
                .SequenceEqual(new[]{"dragon","maned wolfs lady"}),"Custom tags sort, lowercase and deduplicate");
            Expect(Words.CustomTag("L’ŒUVRE__D’ÉTÉ - Niño Straße １２３")=="lœuvre dété niño straße 123",
                "Custom tags preserve accented letters and normalize digits");
            Expect(Words.CustomTag("日本語-猫_한국어/中文")=="日本語 猫 한국어 中文" &&
                Words.Definitions("猫，犬、鳥",true).Length==3,"Custom tags support East Asian text and comma variants");
            Expect(Words.Definitions("Vehicles, Hair, hair",false).SequenceEqual(new[]{"Hair","Vehicles"}),
                "Custom categories preserve capitalization");
            var customMap=new TagMap(TagMap.DefaultRules(),"maned wolfs lady, quest");
            Expect(customMap.Key("Maned_Wolf's-lady")=="maned wolfs lady" && customMap.Key("Quest")=="Android",
                "Custom tag matching respects existing aliases and legacy spellings");
            var chipRows=ProductLayout.Tags(new float[]{145,145,145},150,true,out _,false);
            Expect(chipRows.Count==3 && chipRows[1].width==145,"Settings chips use every row without reserving a toggle");
            Expect(Filter.TierMatch("attendee","attendee","None",null,true) &&
                !Filter.TierMatch("attendee","attendee","None",null,false) &&
                !Filter.TierMatch("none","attendee","Blue",null,true) &&
                !Filter.TierMatch(null,null,null,null,false),"FAM account hints require explicit matching tiers");
            Expect(Filter.EventTags("Furality Ultra – F.Y.N.N. Badge",false).SequenceEqual(
                new[]{"Furality","Furality Ultra","Furality F.Y.N.N."}),"Event tags include convention and tier");
            Expect(Filter.EventTags("StageFlight + Virtual Market + Soaring Fitness",false).Count()==3 &&
                !Filter.EventTags("Ultra Pixel Wings",false).Any(),"Event tags avoid generic tier names outside Furality");
            Expect(Filter.EventTags("FuralitySomna",false).Contains("Furality Somna") &&
                Filter.EventTags("Umbra & Sylva",true).Count()==3,"Event tags support combined names and official abbreviated titles");
            var convention=new Product {name="Furality Ultra Wings",creators="Independent",file=Path.Combine(dir,"event.assetinfo")};
            var conScan=new Scan(); conScan.parts.Add(new Part {data=convention});
            var conCatalog=new Catalog(); var conSettings=new Settings();
            conCatalog.Build(conScan,conSettings);
            var opts=new Filter().SidebarGroups(conCatalog,conSettings);
            Expect(opts["Events"].Contains("Furality Ultra") && !opts["Available from"].Contains("Furality"),
                "FAM event does not imply official distribution");
            convention.famId="abc";
            conCatalog.Build(conScan,conSettings);
            Expect(new Filter().SidebarGroups(conCatalog,conSettings)["Available from"].Contains("Furality"),
                "FAM ID identifies source");
            var order=new List<string>{"cover","a","b","c"};
            Expect(GalleryDraft.Move(order,"a","c",true).SequenceEqual(new[]{"cover","b","c","a"}) &&
                GalleryDraft.Move(order,"c","a",false).SequenceEqual(new[]{"cover","c","a","b"}),"Gallery order inserts before or after without changing the cover");
            CheckDropdowns();
            CheckGrouping(dir);
            if (args.Length>2) CheckRealVariants(args.Skip(2).ToArray());
            string library=Directory.CreateDirectory(Path.Combine(dir,"Products")).FullName;
            string Folder(string p) => Directory.CreateDirectory(Path.Combine(library,p)).FullName;
            void FileAt(string p) => File.WriteAllText(Path.Combine(library,p),"");
            Folder(@"[Creator] Base\[Other] Coat");
            Folder("~ Animations");
            FileAt(@"[Creator] Base\Base v1.unitypackage");
            FileAt(@"[Creator] Base\ABCD-EFGH-IJKL-MNOP.txt");
            FileAt(@"[Creator] Base\README.md");
            FileAt(@"[Creator] Base\[Other] Coat\Coat.unitypackage");
            FileAt(@"[Creator] Base\[Other] Coat\Thumb.png");
            FileAt(@"~ Animations\Walk v1.unitypackage");
            FileAt(@"~ Animations\Walk v10.unitypackage");
            FileAt(@"Loose.unitypackage");
            var settings=new Settings {file=Path.Combine(dir,"settings.json")};
            settings.roots.Add(new Root {path=library,category="Avatars",compatibility="Avatars only",tags="Paid"});
            settings.roots.Add(new Root {path=Folder("~ Animations"),category="Animations",compatibility="Universal"});
            Store.Save(settings);
            var loaded=Store.Load<Settings>(settings.file);
            Scan Run() => new Scanner(loaded,new List<Part>(),default,_=>{},indexFile:Path.Combine(dir,"index")).Run();
            var scan=Run();
            Expect(scan.parts.Count==4 && scan.warnings.Count==0,"nested roots, child, loose grouping");
            var avatar=scan.parts.Single(p=>p.data.name=="Base");
            var child=scan.parts.Single(p=>p.data.name=="Coat");
            var walk=scan.parts.Single(p=>p.data.name=="Walk");
            Expect(child.parent==avatar.data.id && avatar.data.creators=="Creator" && child.Category=="Clothing & Accessories","parent and creator");
            Expect(avatar.images.Count==0 && child.images.Count==1 && avatar.docs.Count==1 && avatar.candidates.Count==1,"media, documentation and key separation");
            Expect(walk.packages.Count==2 && walk.Category=="Animations" && walk.Compatibility=="Universal" && walk.defaults.Contains("Paid"),"nested defaults");
            var concurrent=Store.Load<Product>(avatar.data.file);
            avatar.data.name="Manual"; avatar.data.tags="VRCFury"; Store.Save(avatar.data);
            bool rejected=false;
            try { Store.Save(concurrent); } catch(Store.Conflict) { rejected=true; }
            Expect(rejected,"concurrent save rejected");
            FileAt(@"[Creator] Base\Base v2.unitypackage");
            scan=Run();
            var catalog=new Catalog {project="Avatars"};
            catalog.Build(scan);
            var item=catalog.Find(avatar.data.id);
            Expect(item.Data.name=="Manual" && item.packages.Count==2 && !item.search.Contains("ABCD"),"persistent edit, new version and private search");
            var f=new Filter {query="manual",category="Avatars"};
            int Count()=>f.Results(catalog,new Dictionary<string,long>()).Count();
            Expect(Count()==1,"search");
            f.Cycle("Features","VRCFury"); f.Cycle("Features","VRCFury");
            Expect(Count()==0,"exclusion");
            f.Cycle("Dependencies","Dependencies Met");f.Cycle("Dependencies","Dependencies Missing");
            Expect(f.states.Count==2,"exclusive states");
            f=new Filter {scope="Worlds"};
            Expect(Count()==1,"world plus universal");
            item.Data.merged.Add(child.data.id);Store.Save(item.Data);
            catalog.Build(Run());
            Expect(catalog.items.Count==3 && catalog.Find(child.data.id).packages.Count==3,"logical merge");
            item.Data.merged.Clear();Store.Save(item.Data);catalog.Build(Run());
            Expect(catalog.items.Count==4 && catalog.Find(child.data.id).Data.name=="Coat","reverse merge");
            catalog.registry["demo.package"]="1.10.1";
            Expect(catalog.Check(new Dependency {package="missing",alternatives="demo.package",range=">=1.2 <2"})=="Satisfied","dependency alternatives and numeric versions");
            Expect(Listing.Presence(30,1)=="Partially installed" && Listing.Presence(2,2)=="Installed" &&
                Listing.Presence(0,0)=="Installation unknown" && Listing.Presence(1,0)=="Not installed","installation evidence thresholds");
            var local=catalog.Find(avatar.data.id);
            local.packages.Last().status="Installed";
            local.Data.dependencies.Add(new Dependency {package="missing"});
            local.Installation();local.Index(catalog);
            Expect(local.tags.Contains("Installed Version Unknown") && local.dependency=="Dependencies Missing","independent dependency and install states");
            local.packages.Last().exact=true; local.Installation();
            Expect(local.update,"verified older release");
            string rootPath=avatar.Folder;
            var separate=new Product {file=Path.Combine(rootPath,"split.assetinfo"),name="Separated",selection=new List<string>{"Base v2.unitypackage"}};
            Store.Save(separate);
            catalog.Build(Run());
            Expect(catalog.Find(separate.id).packages.Count==1 && catalog.Find(avatar.data.id).packages.Count==1,"exclusive split file ownership");
            Directory.Move(rootPath,Path.Combine(library,"[Creator] Renamed"));
            catalog.Build(Run());
            Expect(catalog.Find(avatar.data.id).Data.name=="Manual" && catalog.Find(avatar.data.id).main.Folder.EndsWith("Renamed"),"folder rename retains identity");
            File.Move(Path.Combine(library,"Loose.unitypackage"),Path.Combine(dir,"removed"));
            catalog.Build(Run());
            Expect(catalog.items.Any(i=>i.main.missingPackages && i.tags.Contains("Missing Files")),"missing inventory preserved");
            Folder("[Bad] Invalid");
            File.WriteAllText(Path.Combine(library,@"[Bad] Invalid\broken.assetinfo"),"{");
            var malformed=Run();
            Expect(malformed.warnings.Count>0 && malformed.parts.Count==5,"corrupt sidecar isolated");
            FileAt(@"~ Animations\Walk v11.unitypackage");
            var targeted=new Scanner(loaded,malformed.parts,default,_=>{},Folder("~ Animations"),indexFile:Path.Combine(dir,"index")).Run();
            Expect(targeted.parts.Count==5 && targeted.parts.Single(p=>p.data.id==walk.data.id).packages.Count==3,"targeted incremental rescan");
            var legacy=Path.Combine(dir,"legacy.assetinfo");
            File.WriteAllText(legacy,"{\"schema\":1,\"creator\":\"A\",\"name\":\"Old\",\"id\":\""+Guid.NewGuid().ToString("N")+"\",\"unrecognized\":1}");
            var migrated=Store.Load<Product>(legacy);
            Expect(migrated.creators=="A" && migrated.schema==Store.Version && Store.Json(migrated).Contains("unrecognized"),"migration and extra fields");
            var limits=settings.limits;
            Package PackageFor(string path) => new Package {path=path,size=new FileInfo(path).Length,stamp=File.GetLastWriteTimeUtc(path).Ticks};
            string package=Path.Combine(dir,"sample.unitypackage");
            Tar(package,"Assets/Model.obj");
            var sample=PackageFor(package);
            var inspected=Archive.Inspect(sample,limits,default,true,Path.Combine(dir,"manifest"));
            Expect(inspected.files.Single().Model,"read-only package inspection");
            var bytes=Encoding.ASCII.GetBytes("v 0 0 0\nv 1 0 0\nv 0 1 0\nf 1 2 3\n");
            Expect(Geometry.Parse(bytes,"mesh.obj",limits,default).triangles.Count==3,"OBJ triangulation");
            Tar(package,"Assets/../Escape");
            rejected=false;
            try { Archive.Inspect(PackageFor(package),limits,default,true,Path.Combine(dir,"manifest")); } catch(InvalidDataException) {rejected=true;}
            Expect(rejected,"unsafe pathname rejected");
            rejected=false;
            try { Geometry.Parse(bytes,"mesh.obj",new Limits { vertices=2 },default); } catch (InvalidDataException) { rejected=true; }
            Expect(rejected,"mesh limit");
            Tar(package,"Assets/Model.obj");
            rejected=false;
            try { Archive.Inspect(PackageFor(package),new Limits {entries=1},default,true,Path.Combine(dir,"manifest")); } catch(InvalidDataException) {rejected=true;}
            Expect(rejected,"archive entry limit");
            var watch=System.Diagnostics.Stopwatch.StartNew();
            var many=new Scan();
            for (int i=0;i<5000;i++)
                many.parts.Add(new Part {data=new Product { name="Demo "+i,file=Path.Combine(dir,i+".assetinfo") }, category="Tools" });
            catalog.Build(many);
            f=new Filter {scope="All",query="demo"};
            Expect(Count()==5000,"index and search 5,000 synthetic listings in "+watch.ElapsedMilliseconds+" ms");
            var png=Path.Combine(dir,"test.png");
            File.WriteAllBytes(png,Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII="));
            Expect(Images.Valid(Images.Load(png,128,limits,false),128),"Windows thumbnail decode");
            var image=GalleryDownload.Fetch("cdn.example.com/media?size=96",limits,default,new ImageStub(File.ReadAllBytes(png)));
            var index=new GalleryIndex();
            index.Add("local.png",png,limits);
            Expect(index.Match(image)=="local.png","Downloaded image matches existing local file by content");
            image.hash="different-encoding";
            Expect(index.Match(image)=="local.png","Decoded previews match despite different encodings");
            image.moving=true; image.hash="animated";
            Expect(index.Match(image)==null,"Preserve motion alongside the matching still");
            string downloaded=Path.Combine(dir,image.name);
            Expect(image.name.EndsWith(".png") && Images.Valid(image.preview,96) && !File.Exists(downloaded),"Direct image link uses decoded file type and stages preview");
            GalleryDownload.Save(dir,new[]{image},()=>false);
            Expect(!File.Exists(downloaded) && GalleryDownload.Save(dir,new[]{image},()=>true) && File.ReadAllBytes(downloaded).SequenceEqual(File.ReadAllBytes(png)),
                "Image save rolls back on conflict and preserves original bytes on success");
            var cover=new Product {name="Gallery",file=Path.Combine(dir,"cover.assetinfo"),images=new List<string>{image.name}};
            Store.Save(cover);
            var mediaScan=new Scan();
            mediaScan.parts.Add(new Part {data=Store.Load<Product>(cover.file)});
            var mediaCatalog=new Catalog();
            mediaCatalog.Build(mediaScan);
            var saved=mediaCatalog.Find(cover.id);
            Expect(saved.PreferredImage==downloaded && saved.gallery.Single()==downloaded && Images.Valid(Images.Load(saved.PreferredImage,320,limits,false),320),
                "Saved download becomes the product gallery and card thumbnail");
            // Reproduce a cover chosen from automatically discovered files. The sidecar
            // stores just the thumbnail, even when the image is outside the scanned folder.
            var mediaOwner=saved.main;
            mediaOwner.data.images.Clear();
            mediaOwner.data.thumbnail=image.name;
            saved.Combine();
            var mediaDraft=Store.Copy(mediaOwner.data);
            var mediaRows=new GalleryDraft(mediaOwner,mediaDraft,saved);
            Expect(saved.PreferredImage==downloaded && mediaRows.shown.Single()==image.name &&
                mediaRows.Heading.Contains("1 image") && !mediaRows.Heading.Contains("0"),
                "Media counts the thumbnail when images and tutorials are empty");
            mediaOwner.images.Add(downloaded);
            mediaDraft.removedImages.Add(image.name);
            Expect(new GalleryDraft(mediaOwner,mediaDraft,saved).Count==0,"Removed image stays out of scanned gallery");
            mediaDraft.removedImages.Clear();
            mediaDraft.hidden.Add(image.name);
            mediaDraft.images.Add("next.png");
            Expect(new GalleryDraft(mediaOwner,mediaDraft,saved).Primary(mediaOwner,mediaDraft)=="next.png","Hidden thumbnail yields to first shown image");
            mediaDraft.hidden.Clear(); mediaDraft.images.Clear();
            mediaDraft.images.Add(image.name.ToUpperInvariant());
            mediaDraft.images.Add("pending.png");
            mediaDraft.images.Add("old.ico");
            mediaOwner.videos.Add(Path.Combine(dir,"local.mp4"));
            mediaDraft.tutorials.Add(new Tutorial {url="local.mp4"});
            mediaDraft.tutorials.Add(new Tutorial {url="https://youtu.be/1234567890A"});
            mediaDraft.hidden.Add("local.mp4");
            mediaRows=new GalleryDraft(mediaOwner,mediaDraft,saved);
            Expect(mediaRows.Count==4 && mediaRows.images.Count==2 && mediaRows.shown.Count==3 &&
                mediaRows.hidden.Single()=="local.mp4","Media counts staged, discovered and manual previews once across visibility groups");
            var secondary=new Part {data=new Product {file=Path.Combine(dir,"other","other.assetinfo")}};
            secondary.images.Add(Path.Combine(dir,"other","extra.png"));
            secondary.videos.Add(Path.Combine(dir,"other","extra.mp4"));
            saved.parts.Add(secondary);
            saved.Combine();
            mediaRows=new GalleryDraft(mediaOwner,mediaDraft,saved);
            Expect(mediaRows.Count==6 && mediaRows.videos.Count==3 &&
                new GalleryDraft(secondary,secondary.data,saved).Count==2,"Media aggregates merged listings and isolates a location edit");
            mediaDraft.tutorials.Clear();
            mediaRows=new GalleryDraft(mediaOwner,mediaDraft,saved);
            Expect(mediaRows.Count==5 && mediaRows.videos.Count==2,"Media reflects unsaved tutorial removals");
            saved.parts.Remove(secondary);
            mediaOwner.images.Clear(); mediaOwner.videos.Clear();
            mediaOwner.data.hidden.Add(image.name);
            saved.Combine();
            mediaRows=new GalleryDraft(mediaOwner,mediaOwner.data,saved);
            Expect(saved.PreferredImage==null && mediaRows.hidden.Single()==image.name &&
                mediaRows.shown.Count==0,"Media keeps hidden cover selectable and out of the public gallery");
            mediaOwner.data.hidden.Clear(); saved.Combine();
            Expect(saved.PreferredImage==downloaded && new GalleryDraft(mediaOwner,mediaOwner.data,null).Count==1,
                "Media restores the cover and works without a previously selected detail page");
            Expect(new GalleryDraft(secondary,new Product(),null).Count==2 &&
                new GalleryDraft(mediaOwner,new Product(),null).Heading=="Gallery","Media distinguishes discovered files from an empty product");
            bool rejectedImage=false;
            try { GalleryDownload.Fetch("cdn.example.com/fake.png",limits,default,new ImageStub(Encoding.UTF8.GetBytes("<html>error</html>"))); }
            catch (InvalidDataException) { rejectedImage=true; }
            Expect(rejectedImage,"Reject HTML disguised as a gallery image");
            // Opaque red beside invisible blue, then two half-transparent green pixels.
            foreach (var alphaTest in new[]{
                ("png","iVBORw0KGgoAAAANSUhEUgAAAAQAAAACCAYAAAB/qH1jAAAAAXNSR0IArs4c6QAAAARnQU1BAACxjwv8YQUAAAAJcEhZcwAADsMAAA7DAcdvqGQAAAASSURBVBhXY/jPwABDDVCMKgAAzWsL9ydrglYAAAAASUVORK5CYII="),
                ("tiff","SUkqAB4AAACAP8AAB/gGCQaCoCBwOBQeHQmFgCAgEAD+AAQAAQAAAAAAAAAAAQQAAQAAAAQAAAABAQQAAQAAAAIAAAACAQMABAAAAOQAAAADAQMAAQAAAAUAAAAGAQMAAQAAAAIAAAARAQQAAQAAAAgAAAAVAQMAAQAAAAQAAAAWAQQAAQAAAAIAAAAXAQQAAQAAABYAAAAaAQUAAQAAAOwAAAAbAQUAAQAAAPQAAAAcAQMAAQAAAAEAAAAoAQMAAQAAAAIAAAA9AQMAAQAAAAIAAABSAQMAAQAAAAIAAAAAAAAACAAIAAgACAAAdwEA6AMAAAB3AQDoAwAA")})
            {
                var path=Path.Combine(dir,"alpha."+alphaTest.Item1);
                File.WriteAllBytes(path,Convert.FromBase64String(alphaTest.Item2));
                var original=Images.Load(path,128,limits,false);
                Expect(original[11]==255 && original[15]==0 && original[19]==128,"Opaque, clear and partial alpha · "+alphaTest.Item1);
                var draft=new GalleryDownload {name=Path.GetFileName(path),bytes=File.ReadAllBytes(path)};
                Expect(Images.Expand(path,4096,limits).SequenceEqual(original) &&
                    Images.Expand(draft.name,4096,limits,draft).SequenceEqual(original),
                    "Expanded local and staged images preserve pixels and alpha · "+alphaTest.Item1);
                var scaled=Images.Load(path,2,limits,false);
                Expect(scaled[8]>240 && scaled[10]<5 && scaled[11]>100 && scaled[11]<155 &&
                       scaled[13]>240 && Math.Abs(scaled[15]-128)<=2,"Alpha-aware thumbnail reduction · "+alphaTest.Item1);
            }
            var gif=Path.Combine(dir,"clip.gif");
            var webp=Path.Combine(dir,"clip.webp");
            File.WriteAllBytes(gif,Convert.FromBase64String("R0lGODlhBAAEAPAAAP8AAAAAACH/C05FVFNDQVBFMi4wAwEAAAAh+QQACgAAACwAAAAABAAEAAACBISPCQUAIfkEABQAAAAsAAAAAAQABACAAAD/AAAAAgSEjwkFADs="));
            File.WriteAllBytes(webp,Convert.FromBase64String("UklGRvIAAABXRUJQVlA4WAoAAAACAAAAPwAAPwAAQU5JTQYAAAD/////AABBTk1GZgAAAAAAAAAAAD8AAD8AAGQAAAJWUDggTgAAAPADAJ0BKkAAQAA+kUigTCWkIyIiCACwEglpANPKgAAQO5PBFtpncQAA/u6mP/+A3XxbTL//c4H/c4H/c4H8bUMmF46a8hlzfD4pkAAAAEFOTUZYAAAAAAAAAAAAPwAAPwAAyAAAAFZQOCBAAAAAFAMAnQEqQABAAD6RQJhMAiAAASCWkAABBkRPWh6ab4AAAP71WL//+5wP/9nA//2cD+Ov/16pa5Oj+WlsHAAAAA=="));
            var raw=File.ReadAllBytes(webp);
            var single=Path.Combine(dir,"single.webp");
            File.WriteAllBytes(single,Encoding.ASCII.GetBytes("RIFF").Concat(BitConverter.GetBytes(90)).Concat(Encoding.ASCII.GetBytes("WEBP")).Concat(raw.Skip(68).Take(86)).ToArray());
            Expect(Images.Valid(Images.Load(single,128,limits,false),128),"static WebP frame");
            foreach (string file in new[]{gif,webp})
            {
                Motion playing=null;
                var motion=Motion.Read(file,128,limits,default,progress:clip=>playing=clip);
                Expect(playing!=null && playing.frames.Count==2 && playing.Duration==300 && playing!=motion,"Animated preview publishes playable frames "+Path.GetExtension(file));
                Expect(motion.frames.Count==2 && motion.Duration==300 && motion.frames[0][8]>200 &&
                    motion.frames[1][10]>200,"timed frames "+Path.GetExtension(file));
                Expect(Images.Load(file,128,limits,false)[8]>200,"stable first frame "+Path.GetExtension(file));
            }
            var iconDir=Directory.CreateDirectory(Path.Combine(dir,"icons")).FullName;
            var iconIni=Path.Combine(iconDir,"desktop.ini");
            File.WriteAllText(iconIni,"[.ShellClassInfo]\r\nInfoTip=Preserve me\r\n",Encoding.Unicode);
            FolderIcon.Set(iconDir,gif,limits);
            FolderIcon.Set(iconDir,gif,limits);
            var generated=File.ReadAllBytes(Path.Combine(iconDir,".rycia-toolbox.ico"));
            Expect(BitConverter.ToUInt16(generated,4)==6 && generated[86]==0 && generated[87]==0 && File.ReadAllText(iconIni).Contains("Preserve me") &&
                File.ReadAllText(iconIni).Contains("IconResource=.rycia-toolbox.ico,0"),"Explorer icon uses six square sizes and preserves existing folder settings");
            File.SetAttributes(iconIni,FileAttributes.Normal);
            File.SetAttributes(iconDir,FileAttributes.Directory);
            FileAt(@"[Creator] Renamed\Tutorial.mp4");
            FileAt(@"[Creator] Renamed\Tutorial.en.srt");
            catalog.Build(Run());
            var tutorial=catalog.Find(avatar.data.id).videos.Single();
            Expect(Media.Tracks(tutorial).Single().EndsWith("Tutorial.en.srt"),"automatic local video and caption pairing");
            var cues=Cue.Parse("WEBVTT\n\n00:00.500 --> 00:02.000 align:start\nHello\nworld\n\n2\n00:00:03,000 --> 00:00:04,500\nAgain\n");
            Expect(cues.Count==2 && Cue.Index(cues,.5)==0 && Cue.Index(cues,2)==-1 && Cue.Index(cues,4)==1,"VTT and SRT timing");
            Expect(Media.YouTube("https://youtu.be/1234567890A?t=42")=="1234567890A" &&
                Media.YouTube("https://www.youtube.com/watch?v=1234567890A&list=x")=="1234567890A" &&
                Media.YouTube("https://youtube.com.invalid/watch?v=1234567890A")==null,"YouTube URL validation");
            var wheel=new WheelScroll();
            wheel.Push(0,3,400,0);
            float mid=wheel.Advance(0,400,.04);
            Expect(mid>0 && mid<60 && wheel.Active,"Smooth scrolling eases between wheel steps");
            wheel.Push(mid,3,400,.04);
            Expect(wheel.Advance(mid,400,1)==120 && !wheel.Active,"Consecutive scrolls keep the requested distance");
            wheel.Push(120,3,400,1);
            wheel.Push(120,-3,400,1.01);
            Expect(wheel.Advance(120,400,2)==60,"Reversing scroll immediately reverses direction");
            wheel.Push(60,5,400,2);
            Expect(wheel.Advance(60,21,3)==21 && !wheel.Active,"Scroll clamps after a resize");
            var view=new MediaView();
            view.Layout(800,600,2);
            Expect(view.Width==800 && view.Height==400 && view.U==1 && view.V==1,"Fit widescreen video without cropping");
            view.Wheel(-12,200,50);
            view.Layout(800,600,2);
            Expect(Math.Abs(view.X+200/(800*view.Zoom)-.75)<.0001 && Math.Abs(view.Y+50/(400*view.Zoom)-.625)<.0001,
                "Wheel keeps the detail beneath the pointer");
            view.Wheel(-200,0,0);
            view.Layout(800,600,2);
            view.Pan(-100000,100000);
            Expect(view.Zoom==8 && view.X==1-view.U/2 && view.Y==view.V/2,"Pan stops at image edges at maximum zoom");
            view.Wheel(200,-24,100);
            view.Layout(800,600,2);
            Expect(view.Zoom==1 && view.X==.5f && view.Y==.5f && view.U==1 && view.V==1,"Zoom out clamps to centered fit");
            view.Layout(800,600,.5f);
            view.Wheel(-18,-100,0);
            view.Reset();
            view.Layout(800,600,.5f);
            Expect(view.Width==300 && view.Height==600 && view.Zoom==1 && view.X==.5f,"Fit resets portrait video after zoom");
            using (var session=new YouTubeSession("1234567890A"))
            {
                string Fetch(string url)
                {
                    var uri=new Uri(url);
                    using var client=new System.Net.Sockets.TcpClient();
                    client.Connect(System.Net.IPAddress.Loopback,uri.Port);
                    client.ReceiveTimeout=5000;
                    using var stream=client.GetStream();
                    var req=Encoding.ASCII.GetBytes("GET "+uri.PathAndQuery+" HTTP/1.1\r\nHost: "+uri.Authority+"\r\n\r\n");
                    stream.Write(req,0,req.Length);
                    using var reader=new StreamReader(stream);
                    var response=reader.ReadToEnd();
                    return response.Substring(response.IndexOf("\r\n\r\n",StringComparison.Ordinal)+4);
                }
                var html=Fetch(session.Address);
                session.Pause(true);
                Expect(html.Contains("1234567890A") && Fetch(session.Address+"sync/3500/60000/1")=="pause" &&
                    !session.Playing && session.Time==3.5 && session.Duration==60,"local player sync and pause");
                session.Pause(false);
                Expect(Fetch(session.Address+"sync/3500/60000/0")=="play" && session.Playing,"Play button updates remote playback");
                Expect(Fetch(session.Address+"sync/3600/60000/0")=="" && !session.Playing &&
                    Fetch(session.Address+"sync/3700/60000/1")=="" && session.Playing,"Companion follows browser pause and resume");
                session.Seek(10.25);
                Expect(Fetch(session.Address+"sync/4500/60000/1")=="10.250" &&
                    Fetch(session.Address+"sync/10250/60000/1")=="","transcript seek command consumed once");
            }
            var tree=new Inspection();
            tree.files.Add(new Member {path="Assets/Creator/Model/Coat.prefab",guid="one",hash=Store.Hash("body"),bytes=4,metaHash=Store.Hash("meta")});
            tree.files.Add(new Member {path="Assets/Creator/Model/Shared.mat",guid="two",hash=Store.Hash("data"),bytes=4});
            var ids=new Dictionary<string,string>();
            InstallReport Compare(string path="")=>InstallReport.Compare(dir,path,tree,ids,default);
            var moved=Directory.CreateDirectory(Path.Combine(dir,"Assets","Relocated")).FullName;
            Expect(Compare().Status=="Not installed","missing project files");
            File.WriteAllText(Path.Combine(moved,"Shared.mat"),"data");
            ids["two"]="Assets/Relocated/Shared.mat";
            Expect(Compare().Status=="Partially installed","shared material alone is partial");
            var prefab=Path.Combine(moved,"Coat.prefab");
            File.WriteAllText(prefab,"body"); File.WriteAllText(prefab+".meta","meta");
            ids["one"]="Assets/Relocated/Coat.prefab";
            var report=Compare();
            Expect(report.Exact && report.moved==2 && report.Status=="Installed","moved GUID and file match");
            ids.Clear();
            Expect(Compare("Assets/Relocated").byPath==2 && Compare("Assets/Relocated").Exact,"manual installation location");
            File.WriteAllText(prefab,"edit");
            report=Compare("Assets/Relocated");
            Expect(report.Status==InstallReport.Modified && report.changed==1 && report.Risk && !report.Exact,"same-size modified prefab triggers warning");
            File.WriteAllText(prefab,"body"); File.WriteAllText(prefab+".meta","changed");
            Expect(Compare("Assets/Relocated").Risk,"metadata-only modification protected");
            var merged=new Settings {categories="Textures, Materials, Materials and Textures, Stone and Clay"};
            Expect(merged.Categories.Count(x=>x=="Materials & Textures")==1 && !merged.Categories.Contains("Textures")
                && !merged.Categories.Contains("Materials") && merged.Categories.Contains("Stone & Clay"),"Single combined category preserves custom entries");
            var legacyFilter=new Filter {category="Textures",states=new() {
                ["Product type|Materials"]=-1, ["Product type|Textures"]=1, ["Product type|Particles and effects"]=1,
                ["Product type|Accessories"]=1, ["Custom|Textures"]=1 }};
            legacyFilter.Restore(false);
            Expect(legacyFilter.category=="Materials & Textures" && legacyFilter.states.Count==4 &&
                legacyFilter.states["Product type|Materials & Textures"]==-1 && legacyFilter.states["Product type|Particles & Effects"]==1 &&
                legacyFilter.states["Product type|Clothing & Accessories"]==1 && legacyFilter.states["Custom|Textures"]==1,
                "Saved categories migrate without losing exclusions or custom tags");
            Expect(Words.Category("Source files")=="Source Files" && Words.Caption("lilToon")=="lilToon" &&
                Words.Caption("Available from")=="Available From","Navigation capitalization preserves brand names");
            Expect(Words.Category("Clothing")==Words.Category("Accessories") && Words.SDK("Avatars only")=="Avatar SDK","category and SDK aliases");
            if (args.Length>1)
            {
                Expect(Images.Icon(args[1]),"ICO is excluded from gallery media");
            }
            if (args.Length>0)
            {
                var real=PackageFor(args[0]);
                var manifest=Archive.Inspect(real,limits,default,true,Path.Combine(dir,"real"));
                Expect(manifest.files.Count>0,"local archive entries "+manifest.files.Count);
                foreach (var model in manifest.files.Where(x=>x.Model).Take(1))
                {
                    var data=Archive.Model(real,model,limits,default,Path.Combine(dir,"preview"));
                    var geo=Geometry.Parse(data,model.path,limits,default);
                    Expect(geo.triangles.Count>0,"local model preview triangles "+geo.triangles.Count/3);
                }
            }
        }
    }
}
