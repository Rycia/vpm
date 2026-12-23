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

    internal static class ToolboxLanguage
    {
        public static readonly string[] Codes={"Auto","en","de","es","fr","pt","ja","ko","zh"};
        public static readonly string[] Names={"Auto","English","Deutsch","Español","Français","Português","日本語","한국어","中文"};
        static readonly Dictionary<string,string[]> phrases=@"Gallery|Galerie|Galería|Galerie|Galeria|ギャラリー|갤러리|图库
Add Image from Files...|Bild aus Datei hinzufügen...|Añadir imagen de archivo...|Ajouter une image locale...|Adicionar imagem de arquivo...|ファイルから画像を追加...|파일에서 이미지 추가...|从文件添加图片...
Fetch missing media from metadata...|Fehlende Medien aus Metadaten laden...|Obtener medios faltantes de los metadatos...|Récupérer les médias manquants via les métadonnées...|Buscar mídias ausentes pelos metadados...|メタデータから不足しているメディアを取得...|메타데이터에서 누락된 미디어 가져오기...|从元数据获取缺失的媒体...
Choose model file...|Modell wählen...|Elegir modelo...|Choisir un modèle...|Escolher modelo...|モデルを選択...|모델 선택...|选择模型...
3D Model Preview|3D-Vorschau|Vista previa 3D|Aperçu 3D|Prévia 3D|3Dプレビュー|3D 미리보기|3D 预览
Zoom|Zoom|Zoom|Zoom|Zoom|ズーム|확대|缩放
Horizontal|Horizontal|Horizontal|Horizontal|Horizontal|水平|가로|水平
Vertical|Vertikal|Vertical|Vertical|Vertical|垂直|세로|垂直
Image URL|Bild-URL|URL de imagen|URL de l’image|URL da imagem|画像URL|이미지 URL|图片网址
Add from URL|URL laden|Añadir URL|Ajouter URL|Adicionar URL|URLから追加|URL로 추가|从网址添加
Preview size|Vorschau|Tamaño|Taille|Tamanho|表示サイズ|미리보기 크기|预览大小
Open|Öffnen|Abrir|Ouvrir|Abrir|開く|열기|打开
Copy|Kopieren|Copiar|Copier|Copiar|コピー|복사|复制
Rebuild index|Index neu erstellen|Reconstruir índice|Reconstruire l’index|Reconstruir índice|インデックスを再構築|색인 다시 만들기|重建索引
Check all packages|Alle Pakete prüfen|Comprobar paquetes|Vérifier les paquets|Verificar pacotes|全パッケージを確認|모든 패키지 확인|检查所有包
Clear thumbnails|Vorschaubilder löschen|Borrar miniaturas|Effacer les vignettes|Limpar miniaturas|サムネイルを消去|썸네일 지우기|清除缩略图
Clear previews|Vorschauen löschen|Borrar vistas previas|Effacer les aperçus|Limpar prévias|プレビューを消去|미리보기 지우기|清除预览
Clear all caches|Alle Caches leeren|Borrar cachés|Vider les caches|Limpar caches|キャッシュをすべて消去|모든 캐시 지우기|清除全部缓存
Sync Package Info with GitHub|Paketinfos mit GitHub abgleichen|Sincronizar paquetes con GitHub|Synchroniser les paquets avec GitHub|Sincronizar pacotes com GitHub|GitHub とパッケージ情報を同期|GitHub와 패키지 정보 동기화|与 GitHub 同步包信息
Sync & Download Data from Store Info|Shopdaten abgleichen und laden|Sincronizar y descargar datos de tiendas|Synchroniser et télécharger les données des boutiques|Sincronizar e baixar dados das lojas|ストア情報を同期・ダウンロード|스토어 정보 동기화 및 다운로드|同步并下载商店数据
Export Database File for Data Contribution|Beitragsdatei exportieren|Exportar archivo de contribución|Exporter un fichier de contribution|Exportar arquivo de contribuição|投稿用データをエクスポート|기여용 데이터 파일 내보내기|导出贡献数据文件
Auto-Capitalize Titles|Titel automatisch großschreiben|Mayúsculas automáticas en títulos|Majuscules automatiques des titres|Maiúsculas automáticas nos títulos|タイトルを自動で大文字化|제목 자동 대문자화|标题首字母自动大写
Current results|Aktuelle Ergebnisse|Resultados actuales|Résultats actuels|Resultados atuais|現在の結果|현재 결과|当前结果
Entire library|Gesamte Bibliothek|Toda la biblioteca|Toute la bibliothèque|Toda a biblioteca|ライブラリ全体|전체 라이브러리|整个资源库
View product|Produkt anzeigen|Ver producto|Voir le produit|Ver produto|商品を見る|제품 보기|查看商品
Open in Explorer|Im Explorer öffnen|Abrir en Explorador|Ouvrir dans l’Explorateur|Abrir no Explorer|エクスプローラーで開く|탐색기에서 열기|在资源管理器中打开
Edit metadata|Metadaten bearbeiten|Editar metadatos|Modifier les métadonnées|Editar metadados|メタデータを編集|메타데이터 편집|编辑元数据
Product Type|Produkttyp|Tipo de producto|Type de produit|Tipo de produto|商品タイプ|제품 유형|商品类型
Licensing|Lizenzen|Licencias|Licences|Licenças|ライセンス|라이선스|许可
Performance|Leistung|Rendimiento|Performances|Desempenho|パフォーマンス|성능|性能
Custom|Eigene Tags|Personalizado|Personnalisé|Personalizado|カスタム|사용자 지정|自定义
Fetch store links|Shoplinks suchen|Buscar tiendas|Chercher les liens|Buscar lojas|販売リンクを取得|상점 링크 찾기|获取商店链接
Paste links|Links einfügen|Pegar enlaces|Coller les liens|Colar links|リンクを貼り付け|링크 붙여넣기|粘贴链接
Refresh store info|Shopdaten aktualisieren|Actualizar tienda|Actualiser la boutique|Atualizar loja|ストア情報を更新|스토어 정보 갱신|刷新商店信息
Language|Sprache|Idioma|Langue|Idioma|言語|언어|语言
Library Settings|Bibliothekseinstellungen|Ajustes de biblioteca|Réglages de bibliothèque|Configurações da biblioteca|ライブラリ設定|라이브러리 설정|资源库设置
Edit Product|Produkt bearbeiten|Editar producto|Modifier le produit|Editar produto|商品を編集|제품 편집|编辑商品
Edit Mode|Bearbeiten|Editar|Modifier|Editar|編集|편집|编辑
Save|Speichern|Guardar|Enregistrer|Salvar|保存|저장|保存
Cancel|Abbrechen|Cancelar|Annuler|Cancelar|キャンセル|취소|取消
Library|Bibliothek|Biblioteca|Bibliothèque|Biblioteca|ライブラリ|라이브러리|资源库
Shared Library|Gemeinsame Bibliothek|Biblioteca compartida|Bibliothèque partagée|Biblioteca compartilhada|共有ライブラリ|공유 라이브러리|共享资源库
Browse|Durchsuchen|Explorar|Parcourir|Explorar|閲覧|둘러보기|浏览
Grid|Raster|Cuadrícula|Grille|Grade|グリッド|격자|网格
List|Liste|Lista|Liste|Lista|リスト|목록|列表
All Assets|Alle Assets|Todos los recursos|Toutes les ressources|Todos os recursos|すべてのアセット|모든 에셋|全部资源
Favorites|Favoriten|Favoritos|Favoris|Favoritos|お気に入り|즐겨찾기|收藏
Avatars|Avatare|Avatares|Avatars|Avatares|アバター|아바타|虚拟形象
Worlds|Welten|Mundos|Mondes|Mundos|ワールド|월드|世界
Prefabs & Systems|Prefabs & Systeme|Prefabs y sistemas|Préfabriqués et systèmes|Prefabs e sistemas|プレハブとシステム|프리팹 및 시스템|预制体与系统
Clothing & Accessories|Kleidung & Zubehör|Ropa y accesorios|Vêtements et accessoires|Roupas e acessórios|衣装・アクセサリー|의상 및 액세서리|服装与配饰
Materials & Textures|Materialien & Texturen|Materiales y texturas|Matériaux et textures|Materiais e texturas|マテリアル・テクスチャ|머티리얼 및 텍스처|材质与纹理
Animations|Animationen|Animaciones|Animations|Animações|アニメーション|애니메이션|动画
Tools|Werkzeuge|Herramientas|Outils|Ferramentas|ツール|도구|工具
Miscellaneous|Sonstiges|Otros|Divers|Outros|その他|기타|其他
Compatibility|Kompatibilität|Compatibilidad|Compatibilité|Compatibilidade|互換性|호환성|兼容性
Available From|Erhältlich bei|Disponible en|Disponible sur|Disponível em|販売元|판매처|可购平台
Acquired From|Erworben bei|Adquirido en|Acquis sur|Adquirido em|購入元|구매처|购买平台
Events|Veranstaltungen|Eventos|Événements|Eventos|イベント|이벤트|活动
Content Warnings|Inhaltswarnungen|Avisos de contenido|Avertissements|Avisos de conteúdo|コンテンツ警告|콘텐츠 경고|内容警告
Features|Funktionen|Funciones|Fonctions|Recursos|機能|기능|功能
Platforms|Plattformen|Plataformas|Plateformes|Plataformas|プラットフォーム|플랫폼|平台
Installation|Installation|Instalación|Installation|Instalação|インストール|설치|安装
Versions|Versionen|Versiones|Versions|Versões|バージョン|버전|版本
Attributes|Eigenschaften|Atributos|Attributs|Atributos|属性|속성|属性
Store Links|Shoplinks|Enlaces de tiendas|Liens marchands|Links de lojas|販売リンク|상점 링크|商店链接
Clear filters|Zurücksetzen|Restablecer|Réinitialiser|Limpar filtros|絞り込み解除|필터 초기화|清除筛选
Newest first|Neueste zuerst|Más recientes|Plus récents|Mais recentes|新しい順|최신순|最新优先
Oldest first|Älteste zuerst|Más antiguos|Plus anciens|Mais antigos|古い順|오래된순|最早优先
Check installations ▾|Installationen prüfen ▾|Ver instalaciones ▾|Vérifier les installations ▾|Ver instalações ▾|インストール状況 ▾|설치 확인 ▾|检查安装 ▾
Check installation status|Installation prüfen|Comprobar instalación|Vérifier l’installation|Verificar instalação|インストール状況を確認|설치 상태 확인|检查安装状态
Open folder|Ordner öffnen|Abrir carpeta|Ouvrir le dossier|Abrir pasta|フォルダーを開く|폴더 열기|打开文件夹
Check installation|Installation prüfen|Verificar instalación|Vérifier l’installation|Verificar instalação|インストールを確認|설치 확인|检查安装
Installed|Installiert|Instalado|Installé|Instalado|インストール済み|설치됨|已安装
Not installed|Nicht installiert|Sin instalar|Non installé|Não instalado|未インストール|설치 안 됨|未安装
Packages|Pakete|Paquetes|Paquets|Pacotes|パッケージ|패키지|包
Dependencies|Abhängigkeiten|Dependencias|Dépendances|Dependências|依存関係|종속성|依赖项
Information|Informationen|Información|Informations|Informações|情報|정보|信息
Basic Information|Grunddaten|Datos básicos|Général|Dados básicos|基本情報|기본 정보|基本信息
Media|Medien|Multimedia|Médias|Mídia|メディア|미디어|媒体
Purchases & Licensing|Käufe & Lizenzen|Compras y licencias|Achats et licences|Compras e licenças|購入・ライセンス|구매 및 라이선스|购买与许可
References|Verweise|Referencias|Références|Referências|参照|참조|引用
Files & Listings|Dateien & Einträge|Archivos y fichas|Fichiers et fiches|Arquivos e itens|ファイル・商品|파일 및 목록|文件与条目
Product|Produkt|Producto|Produit|Produto|商品名|제품|商品
Title|Titel|Título|Titre|Título|タイトル|제목|标题
Creators|Urheber|Creadores|Créateurs|Criadores|作者|제작자|创作者
Sort Title|Sortiertitel|Título de orden|Titre de tri|Título de ordenação|並べ替え名|정렬 제목|排序标题
Tags|Tags|Etiquetas|Étiquettes|Tags|タグ|태그|标签
Categories & Tags|Kategorien & Tags|Categorías y etiquetas|Catégories et étiquettes|Categorias e tags|カテゴリ・タグ|카테고리 및 태그|分类与标签
Custom tags|Eigene Tags|Etiquetas propias|Étiquettes perso.|Tags próprias|カスタムタグ|사용자 태그|自定义标签
Custom categories|Eigene Kategorien|Categorías propias|Catégories perso.|Categorias próprias|カスタムカテゴリ|사용자 카테고리|自定义分类
Maintenance|Wartung|Mantenimiento|Maintenance|Manutenção|メンテナンス|유지 관리|维护
Library Paths|Bibliothekspfade|Rutas de biblioteca|Dossiers de bibliothèque|Pastas da biblioteca|ライブラリパス|라이브러리 경로|资源库路径
Database Sync & Contribution|Datenbankabgleich & Beiträge|Sincronización y aportes|Synchronisation et contributions|Sincronização e contribuições|データベースの同期・投稿|데이터베이스 동기화 및 기여|数据库同步与贡献
Browsing & Scanning|Ansicht & Suche|Exploración y análisis|Navigation et analyse|Navegação e análise|表示・スキャン|탐색 및 스캔|浏览与扫描
Refresh library|Bibliothek aktualisieren|Actualizar biblioteca|Actualiser la bibliothèque|Atualizar biblioteca|ライブラリを更新|라이브러리 새로 고침|刷新资源库
Rescan this product|Produkt neu prüfen|Volver a analizar|Réanalyser le produit|Reexaminar produto|商品を再スキャン|제품 다시 스캔|重新扫描商品
Primary images|Titelbilder|Imágenes principales|Images principales|Imagens principais|メイン画像|대표 이미지|主图
Primary image|Titelbild|Imagen principal|Image principale|Imagem principal|メイン画像|대표 이미지|主图
Shown|Sichtbar|Visibles|Visibles|Visíveis|表示中|표시됨|已显示
Hidden|Versteckt|Ocultas|Masquées|Ocultas|非表示|숨김|隐藏
Hide|Verbergen|Ocultar|Masquer|Ocultar|非表示|숨기기|隐藏
Show|Zeigen|Mostrar|Afficher|Mostrar|表示|표시|显示
Hide all|Alle verbergen|Ocultar todo|Tout masquer|Ocultar tudo|すべて非表示|모두 숨기기|全部隐藏
Show all|Alle zeigen|Mostrar todo|Tout afficher|Mostrar tudo|すべて表示|모두 표시|全部显示
Make Primary|Als Titelbild|Fijar portada|En couverture|Definir capa|メインに設定|대표로 설정|设为主图
Unpin|Lösen|Desfijar|Détacher|Desafixar|固定解除|고정 해제|取消固定
Remove|Entfernen|Quitar|Retirer|Remover|削除|제거|移除
Crop|Zuschnitt|Recortar|Rogner|Cortar|切り抜き|자르기|裁剪
Apply|Übernehmen|Aplicar recorte|Appliquer|Aplicar corte|適用|적용|应用裁剪
Reset|Zurücksetzen|Restablecer|Réinitialiser|Redefinir|リセット|초기화|重置裁剪
Switch to Cropped|Zuschnitt anzeigen|Ver recorte|Voir le recadrage|Mostrar corte|切り抜きに切替|자른 이미지 보기|显示裁剪图
Switch to Uncropped|Original anzeigen|Ver original|Voir l’original|Mostrar original|元の画像に切替|원본 보기|显示原图
More from this creator|Mehr vom selben Autor|Más de este creador|Du même créateur|Mais deste criador|同じ作者の商品|이 제작자의 다른 제품|该作者的更多作品
More from these creators|Mehr von diesen Autoren|Más de estos creadores|Des mêmes créateurs|Mais destes criadores|同じ作者たちの商品|이 제작자들의 다른 제품|这些作者的更多作品".Split('\n')
            .Select(row=>row.TrimEnd('\r').Split('|')).ToDictionary(row=>row[0]);
        public static int Resolve(string choice,string system)
        {
            var code=choice=="Auto"?system:choice;
            return Math.Max(0,Array.IndexOf(Codes,code)-1);
        }
        public static string Translate(string label,int language)
        {
            if (language<=0 || string.IsNullOrEmpty(label)) return label;
            int suffix=label.IndexOf("   ·   ",StringComparison.Ordinal);
            string key=suffix<0?label:label.Substring(0,suffix);
            return phrases.TryGetValue(key,out var row) && language<row.Length?row[language]+label.Substring(key.Length):label;
        }
    }

    internal sealed class Settings : Record
    {
        public string jinxxyProtected = "", gumroadProtected = "", itchProtected = "", patreonProtected = "";
        public bool capitalizeTitles=true, ampersandTitles=true;
        public string language="Auto";
        public bool lookupPackageLinks=true, fillAfterImport=true;
        public List<Root> roots = new();
        public string categories = "", tags = "";
        public int refreshMinutes = 10, cardSize = 215, imageSize = 320;
        public bool list, sidebarRight;
        public bool translateDescriptions;
        public string translationEmailProtected="";
        [JsonProperty("googleProtected")] private string OldGoogleKey { set {} }
        // Consume obsolete settings without retaining the old endpoint in extension data.
        [JsonProperty("translationUrl")] private string OldEndpoint { set {} }
        [JsonProperty("autoTranslate")] private bool OldTranslationFlag { set {} }
        public bool blurAdult=true, blurWarnings=true;
        public List<AliasRule> creatorAliases=new();
        public List<AliasRule> tagAliases=TagMap.DefaultRules();
        public string Creator(string name)
        {
            foreach (var rule in creatorAliases)
                if (!string.IsNullOrWhiteSpace(rule.preferred) && (Words.CI.Equals(rule.preferred.Trim(),name) ||
                    Words.Split(rule.aliases).Contains(name,Words.CI))) return rule.preferred.Trim();
            return Words.Market(name);
        }
        public Limits limits = new();
        [JsonIgnore] public string[] Categories => Words.Split("Avatars, Worlds, Prefabs & Systems, Clothing & Accessories, Shaders, Materials & Textures, Animations, Tools, Audio, Particles & Effects, Source Files, Miscellaneous," + categories).Select(Words.Category).Distinct(Words.CI).ToArray();
        public void Validate()
        {
            if (roots.Any(r => r == null) || limits == null || creatorAliases.Any(r=>r==null)) throw new InvalidDataException();
            if (tagAliases==null || tagAliases.Any(r=>r==null)) throw new InvalidDataException();
            if (string.IsNullOrWhiteSpace(language)) language="Auto";
            foreach (var root in roots)
            {
                if (string.IsNullOrWhiteSpace(root.category)) root.category="Miscellaneous";
                if (string.IsNullOrWhiteSpace(root.compatibility)) root.compatibility="Unknown";
            }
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
        static string Clean(string value)=>Words.Market(Words.Label(value).Trim());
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

    internal sealed class ImageCrop
    {
        public string path="";
        public float zoom=1,x,y;
        public bool enabled=true;
        public (float x,float y,float w,float h) Region(float aspect,float hover=1)
        {
            float z=Math.Clamp(zoom,1,10);
            float w=Math.Min(1,aspect)/z,h=Math.Min(1,1/aspect)/z;
            return ((1-w)*(.5f+.5f*Math.Clamp(x,-1,1))+w*(1-1/hover)*.5f,
                    (1-h)*(.5f-.5f*Math.Clamp(y,-1,1))+h*(1-1/hover)*.5f,w/hover,h/hover);
        }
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
        public bool skipAutoLinks, hideListing;
        public List<string> covers=new();
        public List<ImageCrop> crops=new();
        public IEnumerable<string> Covers()=>covers.Prepend(thumbnail).Where(p=>!string.IsNullOrWhiteSpace(p) && !Images.Icon(p)).Distinct(Words.CI);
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
        public Dictionary<string,long> removedRelated=new();
        public List<Dependency> dependencies = new();
        public List<VersionRules> versionRules = new();
        public List<Variant> packages = new();
        // Only discovery-owned fields are refreshed by the scanner. Never store project state here.
        public List<FoundPackage> inventory = new();

        // A cover can be saved independently of the list of manually associated images.
        public IEnumerable<string> ImageReferences() => images.Concat(Covers());

        public bool RemoveIcons()
        {
            bool changed=Images.Icon(thumbnail);
            if (changed) thumbnail="";
            foreach (var list in new[]{images,hidden,documents,covers,removedImages})
                changed|=list.RemoveAll(Images.Icon)>0;
            changed|=crops.RemoveAll(c=>Images.Icon(c.path))>0;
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
            if (!Guid.TryParse(id, out _) || new System.Collections.IList[] { merged, locations, selection, hidden, images, covers, crops, removedImages,
                ignoredKeys, documents, contributors, tutorials, links, storeFacts, purchases, keys, relations, dependencies, packages, inventory }
                .Any(l => l == null || l.Cast<object>().Any(v => v == null)) ||
                purchases.Any(p=>p.attachments==null || p.attachments.Any(a=>a==null || !a.Valid())) ||
                storeBindings == null || storeFacts.Any(f => f.origins == null || f.origins.Contains(null)) ||
                versionRules==null || versionRules.Any(r=>r==null || r.removed==null || r.added==null || r.added.Contains(null)) ||
                packages.Any(v => v.dependencies == null || v.dependencies.Contains(null) || v.ignoredDetections==null)) throw new InvalidDataException();
            if (string.IsNullOrWhiteSpace(license)) license="Auto";
            if (string.IsNullOrWhiteSpace(rankPC)) rankPC="Unknown";
            if (string.IsNullOrWhiteSpace(rankAndroid)) rankAndroid="Unknown";
            if (string.IsNullOrWhiteSpace(rankIOS)) rankIOS="Unknown";
            foreach (var relation in relations)
                if (string.IsNullOrWhiteSpace(relation.kind)) relation.kind="Compatible With";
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
    internal sealed class Relation
    {
        public string kind = "Compatible With", id = "";
        [JsonProperty(DefaultValueHandling=DefaultValueHandling.Ignore)] public long relatedAt;
    }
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
        public static string Market(string name)=>CI.Equals(name,"VKet") || CI.Equals(name,"V-Ket") || CI.Equals(name,"Virtual Market")?"Virtual Market":name;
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
                "prefabs" or "systems" or "prefabs & systems"=>"Prefabs & Systems",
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
                if ((settings.jinxxyProtected != "" || settings.gumroadProtected != "" || settings.itchProtected != "" || settings.patreonProtected != "" || settings.translationEmailProtected != "") && record.file != Config) throw new InvalidDataException();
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
