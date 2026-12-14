using System.IO.Compression;
using System.Text;

namespace Vending.Docs;

// =====================================================================================
//  Минимальный генератор презентаций PowerPoint (.pptx, 16:9) без внешних шаблонов.
//  Все фигуры создаются вручную (прямоугольники, надписи, изображения, стрелки).
// =====================================================================================

public sealed record Run(string Text, double Size, bool Bold, string Color);

public sealed class Para
{
    public List<Run> Runs { get; } = [];
    public string Align { get; set; } = "l";
    public bool Bullet { get; set; }
    public double SpaceBefore { get; set; }      // в пунктах
    public double Indent { get; set; }
    public double LineSpacing { get; set; } = 1.15;

    public Para() { }

    public Para(string text, double size = 16, bool bold = false, string color = "1F2937")
        => Runs.Add(new Run(text, size, bold, color));

    public Para Add(string text, double size = 16, bool bold = false, string color = "1F2937")
    {
        Runs.Add(new Run(text, size, bold, color));
        return this;
    }
}

public sealed class PptxBuilder
{
    public const double W = 1600, H = 900;          // виртуальные единицы слайда (1 ед. = 7620 EMU = 0,6 пт)
    private const double EmuPerUnit = 7620;
    internal const double UnitsPerPoint = 1 / 0.6;

    private readonly List<Slide> _slides = [];
    private readonly List<string> _titles = [];
    private readonly Dictionary<string, string> _media = new();
    private int _imgSeq;

    public string Title { get; set; } = "Презентация";
    public string Author { get; set; } = "";
    public List<string> FitWarnings { get; } = [];
    public int SlideCount => _slides.Count;

    public Slide Add(string title)
    {
        var s = new Slide(this, _slides.Count + 1);
        _slides.Add(s);
        _titles.Add(title);
        return s;
    }

    internal static long E(double v) => (long)Math.Round(v * EmuPerUnit);

    internal string RegisterImage(string path)
    {
        var ext = Path.GetExtension(path).ToLowerInvariant();
        var name = $"image{++_imgSeq}{ext}";
        _media[name] = path;
        return name;
    }

    internal void CheckFit(int slideNo, string what, double needed, double available)
    {
        if (needed > available + 0.5)
            FitWarnings.Add($"Слайд {slideNo}: текст «{Cut(what, 40)}» — расчётная высота {needed:0} ед. при доступных {available:0}");
    }

    internal string SlideXml(int index) => _slides[index].Xml();
    internal string MediaPath(string name) => _media[name];
    internal IReadOnlyList<string> SlideImages(int index) => _slides[index].Images;

    private static string Cut(string s, int n) => s.Length <= n ? s : s[..n] + "…";

    public void Save(string file)
    {
        if (File.Exists(file)) File.Delete(file);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file))!);
        using var fs = File.Create(file);
        using var zip = new ZipArchive(fs, ZipArchiveMode.Create);

        void Put(string name, string xml)
        {
            var entry = zip.CreateEntry(name, CompressionLevel.Optimal);
            using var stream = entry.Open();
            var bytes = new UTF8Encoding(false).GetBytes(xml);
            stream.Write(bytes, 0, bytes.Length);
        }

        const string relNs = "http://schemas.openxmlformats.org/package/2006/relationships";
        const string offRel = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

        // --- [Content_Types].xml
        var ct = new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>"
            + "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">"
            + "<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>"
            + "<Default Extension=\"xml\" ContentType=\"application/xml\"/>"
            + "<Default Extension=\"png\" ContentType=\"image/png\"/>"
            + "<Default Extension=\"jpeg\" ContentType=\"image/jpeg\"/>"
            + "<Default Extension=\"jpg\" ContentType=\"image/jpeg\"/>"
            + "<Override PartName=\"/ppt/presentation.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml\"/>"
            + "<Override PartName=\"/ppt/slideMasters/slideMaster1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.presentationml.slideMaster+xml\"/>"
            + "<Override PartName=\"/ppt/slideLayouts/slideLayout1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.presentationml.slideLayout+xml\"/>"
            + "<Override PartName=\"/ppt/theme/theme1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.theme+xml\"/>"
            + "<Override PartName=\"/ppt/presProps.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.presentationml.presProps+xml\"/>"
            + "<Override PartName=\"/ppt/viewProps.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.presentationml.viewProps+xml\"/>"
            + "<Override PartName=\"/ppt/tableStyles.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.presentationml.tableStyles+xml\"/>"
            + "<Override PartName=\"/docProps/core.xml\" ContentType=\"application/vnd.openxmlformats-package.core-properties+xml\"/>"
            + "<Override PartName=\"/docProps/app.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.extended-properties+xml\"/>");
        for (var i = 1; i <= _slides.Count; i++)
            ct.Append($"<Override PartName=\"/ppt/slides/slide{i}.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.presentationml.slide+xml\"/>");
        ct.Append("</Types>");
        Put("[Content_Types].xml", ct.ToString());

        // --- _rels/.rels
        Put("_rels/.rels",
            "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>"
            + $"<Relationships xmlns=\"{relNs}\">"
            + $"<Relationship Id=\"rId1\" Type=\"{offRel}/officeDocument\" Target=\"ppt/presentation.xml\"/>"
            + "<Relationship Id=\"rId2\" Type=\"http://schemas.openxmlformats.org/package/2006/relationships/metadata/core-properties\" Target=\"docProps/core.xml\"/>"
            + $"<Relationship Id=\"rId3\" Type=\"{offRel}/extended-properties\" Target=\"docProps/app.xml\"/>"
            + "</Relationships>");

        // --- docProps
        var now = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ");
        Put("docProps/core.xml",
            "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>"
            + "<cp:coreProperties xmlns:cp=\"http://schemas.openxmlformats.org/package/2006/metadata/core-properties\""
            + " xmlns:dc=\"http://purl.org/dc/elements/1.1/\" xmlns:dcterms=\"http://purl.org/dc/terms/\""
            + " xmlns:dcmitype=\"http://purl.org/dc/dcmitype/\" xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\">"
            + $"<dc:title>{Esc(Title)}</dc:title><dc:creator>{Esc(Author)}</dc:creator>"
            + $"<cp:lastModifiedBy>{Esc(Author)}</cp:lastModifiedBy><cp:revision>1</cp:revision>"
            + $"<dcterms:created xsi:type=\"dcterms:W3CDTF\">{now}</dcterms:created>"
            + $"<dcterms:modified xsi:type=\"dcterms:W3CDTF\">{now}</dcterms:modified>"
            + "</cp:coreProperties>");

        var titles = new StringBuilder();
        foreach (var t in _titles) titles.Append($"<vt:lpstr>{Esc(t)}</vt:lpstr>");
        Put("docProps/app.xml",
            "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>"
            + "<Properties xmlns=\"http://schemas.openxmlformats.org/officeDocument/2006/extended-properties\""
            + " xmlns:vt=\"http://schemas.openxmlformats.org/officeDocument/2006/docPropsVTypes\">"
            + "<Application>Microsoft Office PowerPoint</Application>"
            + "<PresentationFormat>Широкоэкранный</PresentationFormat>"
            + $"<Slides>{_slides.Count}</Slides><Notes>0</Notes><HiddenSlides>0</HiddenSlides><MMClips>0</MMClips>"
            + "<ScaleCrop>false</ScaleCrop>"
            + "<HeadingPairs><vt:vector size=\"4\" baseType=\"variant\">"
            + "<vt:variant><vt:lpstr>Тема</vt:lpstr></vt:variant><vt:variant><vt:i4>1</vt:i4></vt:variant>"
            + "<vt:variant><vt:lpstr>Количество слайдов</vt:lpstr></vt:variant>"
            + $"<vt:variant><vt:i4>{_slides.Count}</vt:i4></vt:variant></vt:vector></HeadingPairs>"
            + $"<TitlesOfParts><vt:vector size=\"{_slides.Count}\" baseType=\"lpstr\">{titles}</vt:vector></TitlesOfParts>"
            + "<Company></Company><LinksUpToDate>false</LinksUpToDate><SharedDoc>false</SharedDoc>"
            + "<HyperlinksChanged>false</HyperlinksChanged><AppVersion>16.0000</AppVersion>"
            + "</Properties>");

        // --- presentation.xml + rels
        var sldIds = new StringBuilder();
        var presRels = new StringBuilder();
        presRels.Append($"<Relationship Id=\"rId1\" Type=\"{offRel}/slideMaster\" Target=\"slideMasters/slideMaster1.xml\"/>");
        for (var i = 0; i < _slides.Count; i++)
        {
            sldIds.Append($"<p:sldId id=\"{256 + i}\" r:id=\"rId{2 + i}\"/>");
            presRels.Append($"<Relationship Id=\"rId{2 + i}\" Type=\"{offRel}/slide\" Target=\"slides/slide{i + 1}.xml\"/>");
        }
        var next = 2 + _slides.Count;
        presRels.Append($"<Relationship Id=\"rId{next}\" Type=\"{offRel}/presProps\" Target=\"presProps.xml\"/>");
        presRels.Append($"<Relationship Id=\"rId{next + 1}\" Type=\"{offRel}/viewProps\" Target=\"viewProps.xml\"/>");
        presRels.Append($"<Relationship Id=\"rId{next + 2}\" Type=\"{offRel}/tableStyles\" Target=\"tableStyles.xml\"/>");
        presRels.Append($"<Relationship Id=\"rId{next + 3}\" Type=\"{offRel}/theme\" Target=\"theme/theme1.xml\"/>");

        Put("ppt/presentation.xml",
            "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>"
            + $"<p:presentation xmlns:a=\"{Slide.A}\" xmlns:r=\"{Slide.R}\" xmlns:p=\"{Slide.P}\" saveSubsetFonts=\"1\">"
            + "<p:sldMasterIdLst><p:sldMasterId id=\"2147483648\" r:id=\"rId1\"/></p:sldMasterIdLst>"
            + $"<p:sldIdLst>{sldIds}</p:sldIdLst>"
            + "<p:sldSz cx=\"12192000\" cy=\"6858000\"/><p:notesSz cx=\"6858000\" cy=\"9144000\"/>"
            + "<p:defaultTextStyle><a:defPPr><a:defRPr lang=\"ru-RU\"/></a:defPPr></p:defaultTextStyle>"
            + "</p:presentation>");
        Put("ppt/_rels/presentation.xml.rels",
            "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>"
            + $"<Relationships xmlns=\"{relNs}\">{presRels}</Relationships>");

        Put("ppt/presProps.xml",
            "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>"
            + $"<p:presentationPr xmlns:a=\"{Slide.A}\" xmlns:r=\"{Slide.R}\" xmlns:p=\"{Slide.P}\"/>");
        Put("ppt/viewProps.xml",
            "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>"
            + $"<p:viewPr xmlns:a=\"{Slide.A}\" xmlns:r=\"{Slide.R}\" xmlns:p=\"{Slide.P}\"/>");
        Put("ppt/tableStyles.xml",
            "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>"
            + "<a:tblStyleLst xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" def=\"{5C22544A-7EE6-4342-B048-85BDC9FD1C3A}\"/>");

        // --- тема, мастер, макет
        Put("ppt/theme/theme1.xml", ThemeXml());
        Put("ppt/slideMasters/slideMaster1.xml", MasterXml());
        Put("ppt/slideMasters/_rels/slideMaster1.xml.rels",
            "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>"
            + $"<Relationships xmlns=\"{relNs}\">"
            + $"<Relationship Id=\"rId1\" Type=\"{offRel}/slideLayout\" Target=\"../slideLayouts/slideLayout1.xml\"/>"
            + $"<Relationship Id=\"rId2\" Type=\"{offRel}/theme\" Target=\"../theme/theme1.xml\"/>"
            + "</Relationships>");
        Put("ppt/slideLayouts/slideLayout1.xml",
            "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>"
            + $"<p:sldLayout xmlns:a=\"{Slide.A}\" xmlns:r=\"{Slide.R}\" xmlns:p=\"{Slide.P}\" type=\"blank\" preserve=\"1\">"
            + "<p:cSld name=\"Пустой слайд\"><p:spTree>"
            + "<p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr>"
            + "<p:grpSpPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"0\" cy=\"0\"/><a:chOff x=\"0\" y=\"0\"/><a:chExt cx=\"0\" cy=\"0\"/></a:xfrm></p:grpSpPr>"
            + "</p:spTree></p:cSld><p:clrMapOvr><a:masterClrMapping/></p:clrMapOvr></p:sldLayout>");
        Put("ppt/slideLayouts/_rels/slideLayout1.xml.rels",
            "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>"
            + $"<Relationships xmlns=\"{relNs}\">"
            + $"<Relationship Id=\"rId1\" Type=\"{offRel}/slideMaster\" Target=\"../slideMasters/slideMaster1.xml\"/>"
            + "</Relationships>");

        // --- слайды
        for (var i = 0; i < _slides.Count; i++)
        {
            var slide = _slides[i];
            Put($"ppt/slides/slide{i + 1}.xml",
                "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" + slide.Xml());
            var rels = new StringBuilder(
                $"<Relationship Id=\"rId1\" Type=\"{offRel}/slideLayout\" Target=\"../slideLayouts/slideLayout1.xml\"/>");
            for (var k = 0; k < slide.Images.Count; k++)
                rels.Append($"<Relationship Id=\"rId{k + 2}\" Type=\"{offRel}/image\" Target=\"../media/{slide.Images[k]}\"/>");
            Put($"ppt/slides/_rels/slide{i + 1}.xml.rels",
                "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>"
                + $"<Relationships xmlns=\"{relNs}\">{rels}</Relationships>");
        }

        // --- изображения
        foreach (var (name, path) in _media)
        {
            var entry = zip.CreateEntry("ppt/media/" + name, CompressionLevel.Optimal);
            using var stream = entry.Open();
            var bytes = File.ReadAllBytes(path);
            stream.Write(bytes, 0, bytes.Length);
        }
    }

    private static string MasterXml() =>
        "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>"
        + $"<p:sldMaster xmlns:a=\"{Slide.A}\" xmlns:r=\"{Slide.R}\" xmlns:p=\"{Slide.P}\">"
        + "<p:cSld><p:bg><p:bgRef idx=\"1001\"><a:schemeClr val=\"bg1\"/></p:bgRef></p:bg><p:spTree>"
        + "<p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr>"
        + "<p:grpSpPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"0\" cy=\"0\"/><a:chOff x=\"0\" y=\"0\"/><a:chExt cx=\"0\" cy=\"0\"/></a:xfrm></p:grpSpPr>"
        + "</p:spTree></p:cSld>"
        + "<p:clrMap bg1=\"lt1\" tx1=\"dk1\" bg2=\"lt2\" tx2=\"dk2\" accent1=\"accent1\" accent2=\"accent2\" accent3=\"accent3\" accent4=\"accent4\" accent5=\"accent5\" accent6=\"accent6\" hlink=\"hlink\" folHlink=\"folHlink\"/>"
        + "<p:sldLayoutIdLst><p:sldLayoutId id=\"2147483649\" r:id=\"rId1\"/></p:sldLayoutIdLst>"
        + "<p:txStyles>"
        + "<p:titleStyle><a:lvl1pPr algn=\"l\"><a:defRPr sz=\"4400\" b=\"1\"><a:solidFill><a:schemeClr val=\"tx1\"/></a:solidFill><a:latin typeface=\"+mj-lt\"/><a:ea typeface=\"+mj-ea\"/><a:cs typeface=\"+mj-cs\"/></a:defRPr></a:lvl1pPr></p:titleStyle>"
        + "<p:bodyStyle><a:lvl1pPr marL=\"342900\" indent=\"-342900\"><a:buChar char=\"•\"/><a:defRPr sz=\"2800\"><a:solidFill><a:schemeClr val=\"tx1\"/></a:solidFill><a:latin typeface=\"+mn-lt\"/><a:ea typeface=\"+mn-ea\"/><a:cs typeface=\"+mn-cs\"/></a:defRPr></a:lvl1pPr></p:bodyStyle>"
        + "<p:otherStyle><a:lvl1pPr algn=\"l\"><a:defRPr sz=\"1800\"><a:solidFill><a:schemeClr val=\"tx1\"/></a:solidFill><a:latin typeface=\"+mn-lt\"/><a:ea typeface=\"+mn-ea\"/><a:cs typeface=\"+mn-cs\"/></a:defRPr></a:lvl1pPr></p:otherStyle>"
        + "</p:txStyles></p:sldMaster>";

    private static string ThemeXml()
    {
        const string a = "http://schemas.openxmlformats.org/drawingml/2006/main";
        var ln = (int w) => $"<a:ln w=\"{w}\" cap=\"flat\" cmpd=\"sng\" algn=\"ctr\"><a:solidFill><a:schemeClr val=\"phClr\"/></a:solidFill><a:prstDash val=\"solid\"/><a:miter lim=\"800000\"/></a:ln>";
        var grad = "<a:gradFill rotWithShape=\"1\"><a:gsLst>"
                   + "<a:gs pos=\"0\"><a:schemeClr val=\"phClr\"><a:tint val=\"50000\"/><a:satMod val=\"300000\"/></a:schemeClr></a:gs>"
                   + "<a:gs pos=\"100000\"><a:schemeClr val=\"phClr\"><a:shade val=\"50000\"/><a:satMod val=\"350000\"/></a:schemeClr></a:gs>"
                   + "</a:gsLst><a:lin ang=\"5400000\" scaled=\"0\"/></a:gradFill>";
        return "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>"
               + $"<a:theme xmlns:a=\"{a}\" name=\"ВендСеть\"><a:themeElements>"
               + "<a:clrScheme name=\"ВендСеть\">"
               + "<a:dk1><a:sysClr val=\"windowText\" lastClr=\"000000\"/></a:dk1>"
               + "<a:lt1><a:sysClr val=\"window\" lastClr=\"FFFFFF\"/></a:lt1>"
               + "<a:dk2><a:srgbClr val=\"0F172A\"/></a:dk2><a:lt2><a:srgbClr val=\"F1F5F9\"/></a:lt2>"
               + "<a:accent1><a:srgbClr val=\"2563EB\"/></a:accent1><a:accent2><a:srgbClr val=\"16A34A\"/></a:accent2>"
               + "<a:accent3><a:srgbClr val=\"F59E0B\"/></a:accent3><a:accent4><a:srgbClr val=\"DC2626\"/></a:accent4>"
               + "<a:accent5><a:srgbClr val=\"7C3AED\"/></a:accent5><a:accent6><a:srgbClr val=\"0891B2\"/></a:accent6>"
               + "<a:hlink><a:srgbClr val=\"2563EB\"/></a:hlink><a:folHlink><a:srgbClr val=\"7C3AED\"/></a:folHlink>"
               + "</a:clrScheme>"
               + "<a:fontScheme name=\"ВендСеть\">"
               + "<a:majorFont><a:latin typeface=\"Arial\"/><a:ea typeface=\"\"/><a:cs typeface=\"\"/><a:font script=\"Cyrl\" typeface=\"Arial\"/></a:majorFont>"
               + "<a:minorFont><a:latin typeface=\"Arial\"/><a:ea typeface=\"\"/><a:cs typeface=\"\"/><a:font script=\"Cyrl\" typeface=\"Arial\"/></a:minorFont>"
               + "</a:fontScheme>"
               + "<a:fmtScheme name=\"Office\">"
               + $"<a:fillStyleLst><a:solidFill><a:schemeClr val=\"phClr\"/></a:solidFill>{grad}{grad}</a:fillStyleLst>"
               + $"<a:lnStyleLst>{ln(6350)}{ln(12700)}{ln(19050)}</a:lnStyleLst>"
               + "<a:effectStyleLst><a:effectStyle><a:effectLst/></a:effectStyle><a:effectStyle><a:effectLst/></a:effectStyle><a:effectStyle><a:effectLst/></a:effectStyle></a:effectStyleLst>"
               + "<a:bgFillStyleLst><a:solidFill><a:schemeClr val=\"phClr\"/></a:solidFill>"
               + "<a:solidFill><a:schemeClr val=\"phClr\"><a:tint val=\"95000\"/><a:satMod val=\"170000\"/></a:schemeClr></a:solidFill>"
               + "<a:solidFill><a:schemeClr val=\"phClr\"><a:shade val=\"93000\"/><a:satMod val=\"150000\"/></a:schemeClr></a:solidFill></a:bgFillStyleLst>"
               + "</a:fmtScheme></a:themeElements><a:objectDefaults/><a:extraClrSchemeLst/></a:theme>";
    }

    internal static string Esc(string s) => s
        .Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;")
        .Replace("\r", " ").Replace("\n", " ");
}

public sealed class Slide(PptxBuilder builder, int number)
{
    internal const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    internal const string R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    internal const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";

    private readonly StringBuilder _shapes = new();
    private int _id = 2;

    public int Number { get; } = number;
    internal List<string> Images { get; } = [];

    private static long E(double v) => PptxBuilder.E(v);

    /// <summary>Прямоугольник (при radius &gt; 0 — со скруглёнными углами).</summary>
    public Slide Rect(double x, double y, double w, double h, string? fill, string? stroke = null,
        double strokeW = 1, double radius = 0, int alpha = 100)
        => Preset("rect", x, y, w, h, fill, stroke, strokeW, radius, alpha);

    /// <summary>Фигура из набора автофигур (rightArrow, downArrow, ellipse, ...).</summary>
    public Slide Preset(string prst, double x, double y, double w, double h, string? fill, string? stroke = null,
        double strokeW = 1, double radius = 0, int alpha = 100)
    {
        var id = _id++;
        var av = radius > 0 && prst is "rect" or "roundRect"
            ? $"<a:avLst><a:gd name=\"adj\" fmla=\"val {radius:0}\"/></a:avLst>"
            : "<a:avLst/>";
        var geom = prst == "rect" && radius > 0 ? "roundRect" : prst;
        var fillXml = fill is null
            ? "<a:noFill/>"
            : $"<a:solidFill><a:srgbClr val=\"{fill}\">{(alpha < 100 ? $"<a:alpha val=\"{alpha * 1000}\"/>" : "")}</a:srgbClr></a:solidFill>";
        var lineXml = stroke is null
            ? "<a:ln><a:noFill/></a:ln>"
            : $"<a:ln w=\"{E(strokeW)}\"><a:solidFill><a:srgbClr val=\"{stroke}\"/></a:solidFill></a:ln>";
        _shapes.Append($"<p:sp><p:nvSpPr><p:cNvPr id=\"{id}\" name=\"Shape {id}\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr>"
                       + $"<p:spPr><a:xfrm><a:off x=\"{E(x)}\" y=\"{E(y)}\"/><a:ext cx=\"{E(w)}\" cy=\"{E(h)}\"/></a:xfrm>"
                       + $"<a:prstGeom prst=\"{geom}\">{av}</a:prstGeom>{fillXml}{lineXml}</p:spPr>"
                       + "<p:txBody><a:bodyPr/><a:lstStyle/><a:p/></p:txBody></p:sp>");
        return this;
    }

    public Slide Text(double x, double y, double w, double h, string text, double size = 16, bool bold = false,
        string color = "1F2937", string align = "l", string anchor = "t", double lineSpacing = 1.15)
    {
        var paras = text.Split('\n').Select(t => new Para(t, size, bold, color) { Align = align, LineSpacing = lineSpacing });
        return Rich(x, y, w, h, paras, anchor);
    }

    public Slide Rich(double x, double y, double w, double h, IEnumerable<Para> paras, string anchor = "t")
    {
        var list = paras.ToList();
        if (list.Count == 0) return this;
        var body = new StringBuilder();
        foreach (var p in list) body.Append(ParaXml(p));
        var id = _id++;
        _shapes.Append($"<p:sp><p:nvSpPr><p:cNvPr id=\"{id}\" name=\"Text {id}\"/><p:cNvSpPr txBox=\"1\"/><p:nvPr/></p:nvSpPr>"
                       + $"<p:spPr><a:xfrm><a:off x=\"{E(x)}\" y=\"{E(y)}\"/><a:ext cx=\"{E(w)}\" cy=\"{E(h)}\"/></a:xfrm>"
                       + "<a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom><a:noFill/><a:ln><a:noFill/></a:ln></p:spPr>"
                       + $"<p:txBody><a:bodyPr wrap=\"square\" lIns=\"0\" tIns=\"0\" rIns=\"0\" bIns=\"0\" anchor=\"{anchor}\"/><a:lstStyle/>{body}</p:txBody></p:sp>");
        builder.CheckFit(Number, list[0].Runs[0].Text, EstimateHeight(list, w), h);
        return this;
    }

    /// <summary>Маркированный список (каждый пункт — отдельный абзац).</summary>
    public Slide Bullets(double x, double y, double w, double h, IEnumerable<string> items, double size = 14,
        string color = "1F2937", double gap = 6)
    {
        var paras = items.Select(t => new Para(t, size, false, color) { Bullet = true, SpaceBefore = gap }).ToList();
        return Rich(x, y, w, h, paras);
    }

    /// <summary>Изображение, вписанное в прямоугольник с сохранением пропорций (по центру).</summary>
    public Slide Image(string path, double x, double y, double w, double h, bool frame = true)
    {
        var (iw, ih) = ImageSize(path);
        var scale = Math.Min(w / iw, h / ih);
        var dw = iw * scale;
        var dh = ih * scale;
        var dx = x + (w - dw) / 2;
        var dy = y + (h - dh) / 2;
        if (frame) Rect(dx - 5, dy - 5, dw + 10, dh + 10, "FFFFFF", "CBD5E1", 1, 6);
        var name = builder.RegisterImage(path);
        Images.Add(name);
        var rid = "rId" + (Images.Count + 1);
        var id = _id++;
        _shapes.Append($"<p:pic><p:nvPicPr><p:cNvPr id=\"{id}\" name=\"Picture {id}\"/>"
                       + "<p:cNvPicPr><a:picLocks noChangeAspect=\"1\"/></p:cNvPicPr><p:nvPr/></p:nvPicPr>"
                       + $"<p:blipFill><a:blip r:embed=\"{rid}\"/><a:stretch><a:fillRect/></a:stretch></p:blipFill>"
                       + $"<p:spPr><a:xfrm><a:off x=\"{E(dx)}\" y=\"{E(dy)}\"/><a:ext cx=\"{E(dw)}\" cy=\"{E(dh)}\"/></a:xfrm>"
                       + "<a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom></p:spPr></p:pic>");
        return this;
    }

    private static string ParaXml(Para p)
    {
        var first = p.Runs[0];
        var ppr = new StringBuilder($"<a:pPr algn=\"{p.Align}\"");
        if (p.Bullet) ppr.Append($" marL=\"{E(p.Indent + 22)}\" indent=\"{E(-22)}\"");
        else if (p.Indent > 0) ppr.Append($" marL=\"{E(p.Indent)}\"");
        ppr.Append('>');
        ppr.Append($"<a:lnSpc><a:spcPct val=\"{(int)Math.Round(p.LineSpacing * 100000)}\"/></a:lnSpc>");
        if (p.SpaceBefore > 0) ppr.Append($"<a:spcBef><a:spcPts val=\"{(int)Math.Round(p.SpaceBefore * 100)}\"/></a:spcBef>");
        if (p.Bullet) ppr.Append("<a:buFont typeface=\"Arial\" pitchFamily=\"34\" charset=\"0\"/><a:buChar char=\"•\"/>");
        ppr.Append("</a:pPr>");

        var runs = new StringBuilder();
        foreach (var r in p.Runs)
            runs.Append($"<a:r><a:rPr lang=\"ru-RU\" sz=\"{(int)Math.Round(r.Size * 100)}\" b=\"{(r.Bold ? 1 : 0)}\" dirty=\"0\">"
                        + $"<a:solidFill><a:srgbClr val=\"{r.Color}\"/></a:solidFill><a:latin typeface=\"Arial\"/><a:cs typeface=\"Arial\"/></a:rPr>"
                        + $"<a:t>{PptxBuilder.Esc(r.Text)}</a:t></a:r>");
        return $"<a:p>{ppr}{runs}<a:endParaRPr lang=\"ru-RU\" sz=\"{(int)Math.Round(first.Size * 100)}\" dirty=\"0\"/></a:p>";
    }

    /// <summary>Оценка высоты текста (консервативная: средняя ширина символа 0,56 кегля).</summary>
    public static double EstimateHeight(IReadOnlyList<Para> paras, double width)
    {
        double total = 0;
        foreach (var p in paras)
        {
            var size = p.Runs.Max(r => r.Size);
            var textUnits = p.Runs.Sum(r => r.Text.Length * r.Size * 0.56 * PptxBuilder.UnitsPerPoint);
            var inner = Math.Max(40, width - (p.Bullet ? p.Indent + 22 : p.Indent));
            var lines = Math.Max(1, Math.Ceiling(textUnits / inner));
            total += lines * size * PptxBuilder.UnitsPerPoint * 1.2 * p.LineSpacing + p.SpaceBefore * PptxBuilder.UnitsPerPoint;
        }
        return total;
    }

    internal static (double W, double H) ImageSize(string path)
    {
        var b = File.ReadAllBytes(path);
        if (b.Length > 24 && b[0] == 0x89 && b[1] == 0x50)
            return (ReadBe32(b, 16), ReadBe32(b, 20));
        // JPEG: ищем маркер SOF
        var i = 2;
        while (i + 9 < b.Length)
        {
            if (b[i] != 0xFF) { i++; continue; }
            var marker = b[i + 1];
            if (marker is >= 0xC0 and <= 0xCF && marker is not (0xC4 or 0xC8 or 0xCC))
                return (ReadBe16(b, i + 7), ReadBe16(b, i + 5));
            i += 2 + (int)ReadBe16(b, i + 2);
        }
        return (1600, 900);
    }

    private static double ReadBe32(byte[] b, int o) => (b[o] << 24) | (b[o + 1] << 16) | (b[o + 2] << 8) | b[o + 3];
    private static double ReadBe16(byte[] b, int o) => (b[o] << 8) | b[o + 1];

    internal string Xml() =>
        $"<p:sld xmlns:a=\"{A}\" xmlns:r=\"{R}\" xmlns:p=\"{P}\"><p:cSld><p:spTree>"
        + "<p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr>"
        + "<p:grpSpPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"0\" cy=\"0\"/><a:chOff x=\"0\" y=\"0\"/><a:chExt cx=\"0\" cy=\"0\"/></a:xfrm></p:grpSpPr>"
        + _shapes
        + "</p:spTree></p:cSld><p:clrMapOvr><a:masterClrMapping/></p:clrMapOvr></p:sld>";
}
