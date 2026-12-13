using System;
using System.Collections.Generic;
using System.Linq;
using static Rycia.Toolbox.Words;

namespace Rycia.Toolbox
{
    // Stable Unity asset identifiers only. These lookups do not require any vendor assemblies.
    // Shader metadata covers Poiyomi 7.3–11, lilToon and Mochie's free shaders.
    // The FinalIK component IDs include the shared VRLabs stub references.
    internal static class KnownAssets
    {
        public const string Toon="com.poiyomi.toon";
        public const string Pro="com.poiyomi.pro";
        public const string Mochie="com.mochie.shaders";
        public const string Lil="jp.lilxyzw.liltoon";
        public const string Final="FinalIK";
        public const string MA="nadena.dev.modular-avatar";
        public const string Fury="com.vrcfury.vrcfury";
        public const string D4rk="d4rkpl4y3r.d4rkavataroptimizer";
        public const string Stub="dev.vrlabs.final-ik-stub", MochiePro="com.mochie.pro";
        public static readonly Dictionary<string,string> Names=new(CI);
        public static readonly Dictionary<string,string> Ids=new(CI);
        public static readonly HashSet<string> Shaders=new(CI);

        static KnownAssets()
        {
            Register(Toon,"Poiyomi Toon",true,@"
                00a679886ff24e74585a2a9d37b3c8d7 034460dc851505a42baca2ba6514f9f0 104003ab15a9f7a47b6ef0597225e771
                18de0e547c911de4e804ceaaa97a0b26 19c3926362228c541bbece0b9045e4c5 1b58d372fe360874a8fb767d53f955b0
                1e33a514eb9fe2fcab5900a662e20a5e 1f5101c921ac040249ec82dc99b45ea6 21e56665a7e45184b9013fb9e4f7bc96
                23f6705aff8bf964c87bfb3dd66ab345 24edb77705ad65a49afb831f72747592 3210d19aa4851e148b6848177a017f02
                3b42194eebbc4f849956916f885871ad 3eefd743f727e99419fa501e889c4998 47c3851517c96c84aae06d328a2581f6
                5ca92f1e9fc35504aba297fd1acd62df 68d4032c05798c44eafe02f272e6895c 73da03e2cd0afa940968d9c487e2474d
                743eed0e6bd7ebb4b95435c9609dd42f 7845a1ca48a75804c8925b2bd5680f7f 784867d15973a4847b1a6048d42c1565
                7bca35b6e5a09ee4cbdff5cc54a9bd49 84cc5f571482eadcb8dd963aed60c574 9444ce77bf4418748b1e8591b9d97f85
                997f84ffc30f9ca439a796739ced421c 9ea5d2df175e6f84785d5fffd69809a5 a19e06d869c537d4391955e43f631173
                a6839ad792f95aa41a941c7317aa1fe1 aa7e588ee69e46f429e3daa4b3068311 aaeaef15081a5154eac3e71b584c5472
                ada7ee0bc48583c4f960fbd55c1b1a28 b357c1b1407f3ad4eba47df501cc613c bdbac715113578048ab7114aa3379a1d
                c0aca4001823bf74e8a9538b3075bf56 cef5dc16b30fdbb46b08ab424d41d1c0 d0091594032d90d46b8d5eaeaf065a17
                d141019541e4e44479fbd71ad42a2cf6 d1ab31d9596be9905996ad2c09dfd20b e230c350a15e81e4399c85e0281d79e4
                e813c87245a5fa0448f8aea6588a92ba e99d2df55dac44a4c921122fe7cf6ba7 e9f30272e2d12c945851329f504df73d
                eda2412ac7ab2db45a47a521f6d7d8a6 f2cff6dec266827d2a14489e751bf0f0 fa7f9dc5d41366249bd0098f22c3c1cd
                fc2c2d7b9ec11d34785997ccbb86f496 1513582543e8f6c44b1981e8689f7a52 231d95ff7213dd74f82af136b256fb32
                917b37092bae034459c28c00a3a19b54 9cdbe9241ea4aaa48944028272700834 c933bce24d9d90747a5def016febd042");
            Register(Pro,"Poiyomi Pro",true,@"
                00cf37d2dece34646b62514579918ef3 0113908e12442294caeeb5cc744bb5f4 028e3088845e88647bfb8100985f574e
                047b1f6427de17c4f916a93e160558c7 05757319c71261a46a65943298a32f04 073de4acf517eab43aa107bab29737d2
                07de1c4e011a8404d87a58941b2f27ac 08e7bedf1523b04419532f13c13a1d20 0989aa2988af1b1ab8a60f65f2ff77f0
                0b10769f58ab1e04daaf1bfce08bc3d5 0f550f581c6123a4f957068a13467820 10d401fddf61c5f489779d20deb5f4f3
                12e112dbea893494d8c3bd0c31fd7f29 16fcb9946e59f7b429bca95b8ee69727 1702037df1438bd418c6ec6c49cf3e4f
                1787129096f7e4d45814aa4d2a62d45c 17aeeae9c5de50c418cb596b02c8dbd2 17d7980a85195e9efa8209c65716330b
                19ae8ff077069d1a9a55bd87676d3383 1b50d0b2dd4c62844bc0df72edcda263 1fd8e7229679a3845b764304c0dc6703
                2414d34262f96914c9514d620f3665ad 2563639dc423a614ca32d0f5b9be867e 26ac07420102ed240a482ac0f4e01ba5
                270d9393c2c7dd046b2c76994939b117 2b09c5565a911aa408e2ed561c748377 2b0f5c7e9e6d7ef4ea95a82254d8d42d
                2c046c1ade5c6d84e891cb759942737a 2c4343374fa87f94eacd69e64114aa71 3035dc70bf8c19d419d8fb5f89f474f8
                31d0cefedb252e84084075d254539af1 31f073458988e164292a056cd65c70c7 335c6b3328b8365a3af80ab815ccd7c7
                34127024aef6d024cbba0e4cc31212a0 365b0491cfc8ebb4287379b346cc7890 3788410924b8de4479b9e0fd6ecf6ed0
                38f1750f62307ea9e8971383898971e9 3940adbf318512846854163393be5f08 3b2d04b1ef05b2748a3554ef91b6de3b
                3f3acd13ba201364da4d62be48e5266c 4287dba4d1fb38d44b899145af5fb81a 45093db0c57b60f40b79c5c00586f3c9
                45bbe125d50f32745914a6484ec0bb42 49f68b99e3a3ddaea99a98f4b546cc37 4a841eb4abb430540aea4b3bd4c88391
                4bae13ceb2937334cb42e68da041ad10 4bbe3bcd30e9d2849ace5825f0cb80de 4eb0c0670bc356a4789f6e6b54c1b090
                51f62b97fb7a61a41b06cd33d6b4533e 549710ad55e2f0143a729d524465e291 54d995a8797491b449f0ef3e89590969
                54f7d8e1a4ffc424490f1c9281afb67e 57882b4d0899ad046bcaa235926e9b8c 57f087a000b2c1687ba083ae4f8854de
                5805804d01b6cacc096b8adeed5b5f87 5e09a30c21b060c469cf8df139e913c4 60c5e73583589be4885429004321a97c
                60e25e22ba618fb4ea697234614dea32 6903ff8ef444c7a4f80a7b7e043ac9fa 6c2ebae0a71e33443a1f927d90a2703a
                73721d9fc0f82e94eaf2a88de7e3e7c7 73df619c2f001ea48bd7ed82e4428027 7633fdf1b379b8c4cb0f22e78f8a1f6d
                76a3501b6f96f874abe72562d44fcceb 77f45810ea400c74e929db1f8ea09c47 7902009c3effc214c8539c7e39b73651
                79aa1b65a95ef6e41b65d96248e14c75 7afb3828acd7c05438076bd9ed0dfa7a 7b5064e286288bb4a9e4f02e8fb07148
                7b930b87172049241bbd94d0763b9c48 7c2a1430e7a72a349b8d526029753082 7f0eabb5985d01e94b14a237d2eb9385
                801a441a4b76d524889f18da2063d318 8105408b293cfba4bb1af61bf339cd42 817a582edd559e446b741985e9f5ff64
                834967b1bb2c41f45ab170dfa59afd81 898579c9d1cefe1df9209c190a42d892 8c9fa15670553cb43b993d5f5df2bf53
                8da3d90ffd42e624499ae6a1ca478bee 900c369b3bd7d014abddc2fd202e89d5 903e49ae4cdcd444c9e57b1ec2120b51
                90930906fd2551a4eb4682f2ea790111 91f453b66d212d242b4824aa72c0b70b 92632e57ac725e249ae42b2fc967aa1c
                9488fd9c04e4497eb84c5e23ffbcbd28 959d93de521c1ee4b878b9fba9d242e9 971625927a2ad5a2f8f1e982b7840683
                99410b3a3c4e2a64c852eee29da99cf5 99f6ac0b5cdabb640bced94a9fadd979 9a208f99f4d4b8044b28a1b8715ad139
                9e3834be0ab83294a98a5da91c83d551 9e60d6a1e7945f04c86d4e12d32606c5 9f53ae95ffac3e84188db42145c07ecf
                a11582d439d5e494986c4b421999c03a a24c7f2b5aa9f75478a3abf1a4afc345 a325488a5a703bb4eac4d21a692558ee
                ac8e36318ce81bb4b95d441709822346 b0d3e4835e5fa8e1f9ca6903333a669e b332e0a0d4785a542ab1a0e82867a0f5
                b351bcb3159c4994aa52baf3105d3c39 b4920b37bd3167d44850cedb9e5b1f92 b4ed1bbd171c63b43b8f92181c3abb29
                b51a0565c3e56304b9aa0d9c33ee2664 b5a2786a3d31e5745ab68d6a084f1a2d b5c4f9f4cc4f78f47b38329e73d03f92
                b6ee8d70e15754340800fff8dd1ac39c b71dc029da5f89047b428aa9b4ad3cd2 b81297d1ce121444c8be7fc8a2a80918
                b884419d962809b4681455001cfe5e86 bd7f1ef2d9cc40a42bcd157c0e92f6e5 be84ba87decf1494dab9b92a57be3e87
                bfa66b556e377e347bdf5c4589cd1668 bfc5d98ad6c981e4685715193c67ecf3 c15d868d2d6928b439e22b8fff1fbe8c
                c3a26bf5a5f93e942be1e4a78d753eaf c5ea2891b9bbd8d4cb408a5a07b2bbef c68cf1badbcb4fb47832e19df9d5b13d
                c840163bcf9217c47bd683bd71657ae6 c8eccbb268e6b794299a71d7a3d9a2db cacc5c04e6c6a714eb080f1c1e9dbf21
                cb5e9b95ad801c947addb7c587eb5d3f ccff42a00a09e9847a3e72868227aa53 d268377bdc830d2f08f790eed05d1d2b
                d28a77d052a254d47b46f2359b1663bf db5a0f4b8e49a2146b206aa07f68bff6 dd5dfc6cccb6d1d70bd740d0eb88f6b8
                de86a09af9414654abf8157f356e290c e32ba9b464d4bd147a514c82ec8977d9 e534baafc8abaac4ca7c363b99ae8aad
                e9e18fbf88ba9eb44ab0d683cd27c2a3 eaa3d7f171ca65f49a3a2c33a8c84a4d ed724f6d510f8a4778a06e7cb399715e
                ee0b3cea5aa9f8b49b47793938c72fb7 eef99c75d9ab45048b32d26d213d410a ef4d659770256ba40b893516cd4e7699
                ef8da1467f57747bd8112cc71ade718b fdf48b740347c3e46aa32ab28176262d");
            Register(Mochie,"Mochie",true,@"
                0d1d977ca72938b4bb8f3ed06b9a8645 0df4e76791134454695a4aa95ed80814 1090f65e4e7307941b7844c00b91320a
                1109e9bdc6f65cb44abfa6b4981829dc 256672b5a74611a4f9a5f4bf99bba845 396751a2316820640b493caee7f0c916
                5398f14cd241f2649988529db4480d1c 61dfaeeda7ef44742b40324ecd77f87c 74e814afd5b766447b0de37c532cc8f9
                7c21c744999237049b529bcf3b0f272a 7e018b47cc1d059439656129107b3445 b252ff402bce931488cf8ff5152bf2dc
                cc6f91d2b31e3e4408db75c7c6a5f034");
            Register(Lil,"lilToon",true,@"
                3b4aa19949601f046a20ca8bdaee929f 3b3957e6c393b114bab6f835b4ed8f5d 85d6126cae43b6847aff4b13f4adb8ec
                00795bf598b44dc4e9bd363348e77085 544c75f56e9af8048b29a6ace5f52091 54bc8b41278802d4a81b27fe402994e2
                55706696b2bdb5d4d8541b89e17085c8 7ec9f85eb7ee04943adfe19c2ba5901f f8d9dfac6dbfaaf4c9c3aaf4bd8c955f
                33aad051c4a3a844a8f9330addb86a97 a8d94439709469942bc7dcc9156ba110 efa77a80ca0344749b4f19fdd5891cbe
                7171688840c632447b22ec14e2bdef7e b269573b9937b8340b3e9e191a3ba5a8 fba17785d6b2c594ab6c0303c834da65
                33e950d038b8dfd4f824f3985c2abfb7 94274b8ef5d3af842b9427384cba3a8f 3fb94a39b2685ee4d9817dcaf6542d99
                dce3f3e248acc7b4daeda00daf616b4d 5ba517885727277409feada18effa4a6 bbfffd5515b843c41a85067191cbf687
                c6d605ee23b18fc46903f38c67db701f 67ed0252d63362a4ab23707a720508b7 90f83c35b0769a748abba5d0880f36d5
                9b0c2630b12933248922527d4507cfa9 afa1a194f5a2fd243bda3a17bca1b36e 7e61dbad981ad4f43a03722155db1c6a
                7e398ea50f9b70045b1774e05b46a39f 3eef4aee6ba0de047b0d40409ea2891c 3c79b10c7e0b2784aaa4c2f8dd17d55e
                0c762f24b85918a49812fc5690619178 165365ab7100a044ca85fc8c33548a62 9cf054060007d784394b8b0bb703e441
                6a77405f7dfdc1447af58854c7f43f39 df12117ecd77c31469c224178886498e 8cf5267d397b04846856f6d3d9561da0
                b957dce3d03ff5445ac989f8de643c7f 583a88005abb81a4ebbce757b4851a0d 701268c07d37f5441b25b2cb99fae4b3
                34c2907eba944ed45a43970e0c11bcfd dc9ded9f9d6f16c4e92cbb8f4269ae31 d28e4b78ba8368e49a44f86c0291df58
                1c12a37046f07ac4486881deaf0187ea 0e3ece1bd59542743bccadb21f68318e 62df797f407281640a224388953448cc
                82226adb1a0b8c4418f574cfdcf523da 381af8ba8e1740a41b9768ccfb0416c2 1e50f1bc4d1b0e34cbf16b82589f6407
                69f861c14129e724096c0955f8079012 51b2dee0ab07bd84d8147601ff89e511 d7af54cdd86902d41b8c240e06b93009
                9294844b15dca184d914a632279b24e1 f96a89829ccb1e54b85214550519a8d6 d6e9e297d960d5341b5fe94e3356353b
                ad219df2a46e841488aee6a013e84e36 2bde4bd29a2a70a4d9cf98772a6717ac 8a6ef0489c3ffbf46812460af3d52bb0
                59b5e58e88aae8a4ca42d1a7253e2fb2 8773c83ab40fff24b800f74360819a6c 61b4f98a5d78b4a4a9d89180fac793fc
                fd68f52288a6b0243bf6c217bf0930ea 14006db8206fb304aa86110d57626d40 7a7ac427f85673a45a3e4190fc10bc28
                bdf24b2e925ce8a4fb0e903889a52e0e 2683fad669f20ec49b8e9656954a33a8");
            Register(Final,"FinalIK",false,@"
                6d406d8b892f54ccaa5b0ef4de59944a 552b6be99351d42019784667c84a7d5a 11679c68b0e4448338c1e21138a3596a
                20d3b31ccf0b543f5b659a1c3292d5c5 6c72e1df647af4c0098866e944a04b01 65ace204533ef4c24ac80f11ef8ee8ea
                9823e47edf1dd40c29dfe0ba019f33a6 cc6729d441e4044f482135cdc532367d 5013856973b27429d937d256dc082f2e
                98b9a1a9e9a934b23a7db351dd9ec69e 52af154b35b9e48af96507346dc649ba 6fb82f19cc3ce412892b525300de1141
                a70e525c82ce9413fa4d940ad7fcf1db e8ad84abaddc346b9a51365d3dc292e7 36737232c1e1646399fa0c8cbc087280
                d45baccdcad47264da4758094969d5d5 4db3c450680fd4c809d5ad90a2f24e5f 776adaaacdc5c4e8ab0395120a6e972b
                76b6217e3524c44358e310a531792c50 bfac4fa329d1f4f23814af71a247c14b 197a3a7b95f0e4ac48f171363db95b5b
                45281828b4c9247558c7c695124d6877 484718f2c4ab849829491782b508958a dae00b1bdc58d499396776ce508a5078
                2ccb80eac3b2b4909a63c818e38ae6b8 b7bc22c0304fa3d4086a2e8e451894ef c7e377232abb249ed8b4ef7d7ae933e7
                071793b8887c44ddda2d9dc3a0525167 e2d9a3e673645474bb6716a1c403e3b1 a47eb259ef1b9403599c08fb1e457fcc
                530e73d7a55ff47029c43502e289273f 2ad7f440b73d8470b959b7c9fb12fcfb ee545149746b44547897f32030465e57
                391939450fd8044e3839af08f34c2af8 0098ae58c812d4f599afc603a2d8b4b0 f32aae971577b4a689afe07820935737
                5d9643e11c77c0d4fb27fbcf6ff4839c 4046d96b4054144c0b0fe262b112932c 277df98b5c4b44c71bf8c728da72f815
                41f425a4a83914b04af3f1642c000f5d 537b81dc57e504256a6c74c4bcf6bca9 4c15924752853459490d29011ba18d1d
                271d39b80226e4699829647c96a98758 dd754e329e5ea4f139b08b9271641e12 a98c3501ec8dc43c8a64321bd55c3f63
                5c8218556cda043adb17da42f8151df0 6c38faaae4d939647ae12f04b96e8ef3 bc258957e94624710928e65beef13de4");
            Register(MA,"Modular Avatar",false,@"
                97e46a47dd8a425eb4ce9411defe313d 7ef83cb0c23d4d7c9d41021e544a1978 6fd7cab7d93b403280f2f9da978d8a4f
                42581d8044b64899834d3d515ab3a144 e362b3df8a3d478c82bf5ffe18f622e6 ba18e6eae93342fd8774b3f3f132928a
                49bb23f95a7baca4186efa68bc5891b6 1fad1419b52a42ae89b0df52eb861e47 3b29d45007c5493d926d2cd45a489529
                1bb122659f724ebf85fe095ac02dc339 2df373bf91cf30b4bbd495e11cb1a2ec 229dd561ca024a6588e388160921a70f
                560fdafd46c74b2db6422fdf0e7f2363 d1d979d3cedd4ddd969f414e2ea04fb8 4e6bb6a99e499d2489ccf296662fa3cd
                1895bf16884f4064f8e9550e7493c205 71a96d4ea0c344f39e277d82035bf9bd a5bf908a199a4648845ebe2fd3b5a4bd
                8c8a67d5c01849629fa90c3b2eded93f 04802bf95b218724a9f4b97003067857 7e949680c0864ee7b441d9b2c93b890b
                934543afe4744213b5621aa13a67e3b4 33dac8cfeaeb4c399ddd90597f849f70 89c938d7d8a741df99f2eda501b3a6fe
                0e2d9f1d69e34b92a96e6cc162770fad e113c01563a14226b5e863befe6fe769 208bfa7395e4c9f4292c64fb4545f1c0
                0adf335711644e34b6c635e94ae61fa7 b259b73280ead4e4fbbdafc5e29175d1 762726b8618cac7419e39bdc2b572b3d
                a162bb8ec7e24a5abcf457887f1df3fa 34bd6a44656b4f2aa58598c1d54e2454 2db441f589c3407bb6fb5f02ff8ab541
                09a660aa9d4e47d992adcac5a05dd808");
            Register(Fury,"VRCFury",false,@"
                c87b57302b5d4e1bb6519405620b239c 8028d33728ef49f5b9d44b564480aeff 2d4cd252f8c146639507ecd55bc2b48a
                703106f8586c4f64b5aa39b6b4676684 f70fb861c8004cd4b5af94fd3fd7da0e 26089cfa1cdd4901ad7650f312669353
                973a3360b5c04a279549138b3d548290 325fd324ef90492c8b08804b6f62cc0d 87a8ddd6c72c4860af91d53d67f5955e
                a93df76833a04889b400fea362da558c d9e94e501a2d4c95bff3d5601013d923 a9d54eff01e940488344ceb6934cfb14
                19d6be1140c9472cbc89e515ffd74126 8ef9e6b301ba4ac59c2f7d2b836565e7");
            Register(D4rk,"d4rkAvatarOptimizer",false,@"
                15e0f77126a8696498bf16d06aa7991b");
            Names.Add(Stub,"FinalIK Stub");
            Names.Add(MochiePro,"Mochie Pro");
        }
        static void Register(string key,string name,bool shader,string ids)
        {
            Names.Add(key,name);
            if (shader) Shaders.Add(key);
            foreach (var guid in ids.Split((char[])null,StringSplitOptions.RemoveEmptyEntries)) Ids.Add(guid,key);
        }

        public static string Key(Dependency d)
        {
            if (d.id=="" && Names.ContainsKey(d.package)) return d.package;
            if (d.id=="" && d.package!="") return "";
            return FromName(d.name);
        }
        public static string FromName(string value)
        {
            string name=(value??"").Trim();
            if (CI.Equals(name,"Final IK") || CI.Equals(name,"FinalIK or FinalIK Stub")) return Final;
            if (CI.Equals(name,"Final IK Stub")) return Stub;
            if (CI.Equals(name,"Poiyomi Pro or Poiyomi Toon")) return Pro;
            return Names.FirstOrDefault(pair=>CI.Equals(pair.Value,name)).Key??"";
        }
        public static string Alternative(string key)
        {
            if (CI.Equals(key,Toon)) return Pro;
            if (CI.Equals(key,Pro)) return Toon;
            if (CI.Equals(key,Final)) return Stub;
            if (CI.Equals(key,Stub)) return Final;
            if (CI.Equals(key,Mochie)) return MochiePro;
            return "";
        }
        public static bool Equivalent(string a,string b)=>a!="" && b!="" &&
            (CI.Equals(a,b) || CI.Equals(Alternative(a),b) || CI.Equals(Alternative(b),a));
    }
}
