using System.Text.Json.Serialization;

namespace DeadlockFlowchart.Models;

public enum NodeShape
{
    Bubble,
    RoundedRect,
    Rectangle,
    Circle,
    Diamond
}

public enum NodeKind
{
    Shape,
    Folder
}

public sealed class FlowNode
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Text { get; set; } = "New bubble";
    public NodeKind Kind { get; set; } = NodeKind.Shape;
    public NodeShape Shape { get; set; } = NodeShape.Bubble;
    public double X { get; set; }
    public double Y { get; set; }
    public double Width { get; set; } = 160;
    public double Height { get; set; } = 78;
    public List<string> HeroIds { get; set; } = [];
    public string? ParentFolderId { get; set; }
    public string? FillColor { get; set; }

    [JsonIgnore]
    public bool IsFolder => Kind == NodeKind.Folder;
}

public sealed class FlowEdge
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string FromId { get; set; } = "";
    public string ToId { get; set; } = "";
}

public sealed class FlowchartDocument
{
    public string Title { get; set; } = "Deadlock Flowchart";
    public string? OpenFolderId { get; set; }
    public List<FlowNode> Nodes { get; set; } = [];
    public List<FlowEdge> Edges { get; set; } = [];
}

public sealed class HeroInfo
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string File { get; set; } = "";

    [JsonIgnore]
    public string ImagePath { get; set; } = "";
}
