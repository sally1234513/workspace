using System.Text;

namespace Vending.Diagrams;

/// <summary>Формирование файлов диаграмм в формате .drawio (mxGraphModel).</summary>
public class DrawioBuilder
{
    private readonly StringBuilder _cells = new();
    private readonly Dictionary<string, string> _keys = new();
    private int _id = 1;

    public double PageWidth { get; set; } = 1169;
    public double PageHeight { get; set; } = 826;

    public const string Box = "rounded=0;whiteSpace=wrap;html=1;fillColor=#FFFFFF;strokeColor=#1F2937;fontSize=12;";
    public const string Process = "rounded=1;whiteSpace=wrap;html=1;arcSize=25;fillColor=#EFF6FF;strokeColor=#2563EB;fontSize=12;";
    public const string Decision = "rhombus;whiteSpace=wrap;html=1;fillColor=#FEF3C7;strokeColor=#D97706;fontSize=11;";
    public const string UseCase = "ellipse;whiteSpace=wrap;html=1;fillColor=#EFF6FF;strokeColor=#2563EB;fontSize=11;";
    public const string Actor = "shape=umlActor;verticalLabelPosition=bottom;verticalAlign=top;html=1;outlineConnect=0;fillColor=#1F2937;strokeColor=#1F2937;fontSize=12;";
    public const string External = "rounded=0;whiteSpace=wrap;html=1;fillColor=#F3F4F6;strokeColor=#6B7280;dashed=1;fontSize=11;";
    public const string Boundary = "rounded=0;whiteSpace=wrap;html=1;fillColor=none;strokeColor=#6B7280;dashed=1;verticalAlign=top;fontSize=15;fontStyle=1;";
    public const string Text = "text;html=1;align=left;verticalAlign=middle;strokeColor=none;fillColor=none;fontSize=11;fontColor=#374151;";
    public const string Caption = "text;html=1;align=center;verticalAlign=middle;strokeColor=none;fillColor=none;fontSize=13;fontStyle=1;fontColor=#111827;";
    public const string Arrow = "edgeStyle=orthogonalEdgeStyle;rounded=1;html=1;endArrow=classic;strokeColor=#374151;fontSize=10;";
    public const string Assoc = "edgeStyle=orthogonalEdgeStyle;rounded=1;html=1;endArrow=none;strokeColor=#6B7280;";
    public const string Dashed = "edgeStyle=orthogonalEdgeStyle;rounded=1;html=1;dashed=1;endArrow=open;endFill=0;strokeColor=#6B7280;fontSize=10;";
    public const string Straight = "endArrow=classic;html=1;rounded=0;strokeColor=#374151;fontSize=11;labelBackgroundColor=#FFFFFF;";

    private static string Esc(string s) => s.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;");

    public string Shape(string key, string value, double x, double y, double w, double h, string style)
    {
        var id = "c" + _id++;
        _keys[key] = id;
        _cells.Append($"        <mxCell id=\"{id}\" value=\"{Esc(value)}\" style=\"{style}\" vertex=\"1\" parent=\"2\">\n");
        _cells.Append($"          <mxGeometry x=\"{x}\" y=\"{y}\" width=\"{w}\" height=\"{h}\" as=\"geometry\" />\n        </mxCell>\n");
        return id;
    }

    public string Label(string value, double x, double y, double w, double h, string style = Text) => Shape("t" + _id, value, x, y, w, h, style);

    /// <summary>Связь между фигурами с точками выхода/входа (доли от размеров фигуры).</summary>
    public string Edge(string from, string to, string? label = null, string style = Arrow,
        double exitX = 1, double exitY = 0.5, double entryX = 0, double entryY = 0.5)
    {
        var id = "e" + _id++;
        var full = $"{style}exitX={exitX};exitY={exitY};exitDx=0;exitDy=0;entryX={entryX};entryY={entryY};entryDx=0;entryDy=0;";
        _cells.Append($"        <mxCell id=\"{id}\" value=\"{Esc(label ?? "")}\" style=\"{full}\" edge=\"1\" parent=\"1\" source=\"{_keys[from]}\" target=\"{_keys[to]}\">\n");
        _cells.Append("          <mxGeometry relative=\"1\" as=\"geometry\" />\n        </mxCell>\n");
        return id;
    }

    /// <summary>Стрелка между произвольными точками (для нотации IDEF0).</summary>
    public string Line(double x1, double y1, double x2, double y2, string? label = null, string style = Straight)
    {
        var id = "l" + _id++;
        _cells.Append($"        <mxCell id=\"{id}\" value=\"{Esc(label ?? "")}\" style=\"{style}\" edge=\"1\" parent=\"1\">\n");
        _cells.Append($"          <mxGeometry relative=\"1\" as=\"geometry\">\n            <mxPoint x=\"{x1}\" y=\"{y1}\" as=\"sourcePoint\" />\n            <mxPoint x=\"{x2}\" y=\"{y2}\" as=\"targetPoint\" />\n          </mxGeometry>\n        </mxCell>\n");
        return id;
    }

    public string Save(string name, string fileName)
    {
        var sb = new StringBuilder();
        sb.Append("<mxfile host=\"app.diagrams.net\" version=\"24.7.17\">\n");
        sb.Append($"  <diagram id=\"d{_id}\" name=\"{Esc(name)}\">\n");
        sb.Append($"    <mxGraphModel dx=\"{PageWidth}\" dy=\"{PageHeight}\" grid=\"1\" gridSize=\"10\" guides=\"1\" tooltips=\"1\" connect=\"1\" arrows=\"1\" fold=\"1\" page=\"1\" pageScale=\"1\" pageWidth=\"{PageWidth}\" pageHeight=\"{PageHeight}\" math=\"0\" shadow=\"0\">\n");
        sb.Append("      <root>\n        <mxCell id=\"0\" />\n        <mxCell id=\"1\" parent=\"0\" />\n        <mxCell id=\"2\" value=\"\" style=\"\" parent=\"0\" />\n");
        sb.Append(_cells);
        sb.Append("      </root>\n    </mxGraphModel>\n  </diagram>\n</mxfile>\n");
        File.WriteAllText(fileName, sb.ToString());
        return fileName;
    }
}
