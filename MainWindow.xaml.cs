using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using DeadlockFlowchart.Models;
using DeadlockFlowchart.Services;
using Microsoft.Win32;
using IOPath = System.IO.Path;

namespace DeadlockFlowchart;

public partial class MainWindow : Window
{
    private const double CanvasGrow = 900;
    private const double CanvasMargin = 160;
    private double _canvasWidth = 4800;
    private double _canvasHeight = 3600;
    private const string HeroDragFormat = "DeadlockHeroId";
    private const string ShapeDragFormat = "DeadlockShape";
    private const string DefaultShapeFill = "#B5601C";
    private const string DefaultFolderFill = "#5C401C";
    private static readonly string[] PaletteColors =
    [
        "#B5601C", "#C0392B", "#E67E22", "#F1C40F", "#27AE60",
        "#16A085", "#2980B9", "#8E44AD", "#E91E63", "#795548",
        "#7F8C8D", "#ECF0F1", "#2C3E50"
    ];

    private readonly HeroCatalog _catalog = new();
    private readonly Dictionary<string, FrameworkElement> _nodeViews = new();
    private readonly JsonSerializerOptions _jsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private FlowchartDocument _document = new();
    private readonly HashSet<string> _selectedNodeIds = [];
    private string? _selectedEdgeId;
    private string? _connectFromId;
    private bool _connectMode;
    private NodeShape? _pendingShape;
    private double _zoom = 1.0;

    private FrameworkElement? _dragNode;
    private Point _dragOffset;
    private bool _draggingNode;
    private Point _dragStartCanvas;
    private readonly Dictionary<string, Point> _dragStartPositions = [];
    private bool _marqueeActive;
    private Point _marqueeStart;
    private Rectangle? _marqueeRect;
    private HashSet<string> _marqueeBaseSelection = [];
    private bool _panning;
    private Point _panStart;
    private double _panH;
    private double _panV;

    private string? _linkFromId;
    private Point _linkStartPoint;
    private Line? _previewLine;
    private Point _shapeDragStart;
    private string? _draggingHeroId;
    private Border? _heroGhost;
    private bool _heroDragMoved;
    private bool _ignoreNextNodeContextMenu;
    private readonly Stack<string> _undoStack = new();
    private bool _undoRestoring;
    private int _undoSuspend;
    private bool _redrawing;
    private string? _pendingTextUndo;
    private string? _moveUndoSnapshot;
    private Dictionary<string, string?>? _moveStartParents;
    private FlowchartDocument? _clipboard;
    private string? _draggingColor;
    private bool _colorDragMoved;
    private Border? _colorGhost;
    private string _customColor = "#4FC3F7";
    private bool _suppressShapeClick;
    private Point _shapeButtonDragStart;
    private bool _shapeButtonPressed;

    public MainWindow()
    {
        InitializeComponent();
        Loaded += MainWindow_Loaded;
        PreviewKeyDown += MainWindow_PreviewKeyDown;
        PreviewMouseMove += MainWindow_PreviewMouseMove;
        PreviewMouseDown += MainWindow_PreviewMouseDown;
        PreviewMouseLeftButtonUp += MainWindow_PreviewMouseLeftButtonUp;
        PreviewMouseRightButtonDown += MainWindow_PreviewMouseRightButtonDown;
        PreviewMouseRightButtonUp += MainWindow_PreviewMouseRightButtonUp;
        PreviewMouseMove += MainWindow_LinkPreviewMouseMove;
    }

    private void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        _catalog.Load();
        BuildHeroPalette();
        BuildColorPalette();
        LoadDocument(SampleChart.Create());
        Dispatcher.BeginInvoke(FitToContent, System.Windows.Threading.DispatcherPriority.Loaded);
        SetStatus("Example chart loaded. Click bubble text to edit it, drag heroes in, or click Shapes to add more.");
    }

    private void BuildHeroPalette(string filter = "")
    {
        HeroPalette.Children.Clear();
        foreach (var hero in _catalog.Heroes)
        {
            if (!string.IsNullOrWhiteSpace(filter) &&
                hero.Name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0)
            {
                continue;
            }

            var tile = CreateHeroTile(hero, 52, true);
            HeroPalette.Children.Add(tile);
        }
    }

    private Border CreateHeroTile(HeroInfo hero, double size, bool draggable)
    {
        var image = new Image
        {
            Source = _catalog.GetImage(hero.Id),
            Width = size,
            Height = size,
            Stretch = Stretch.UniformToFill
        };

        var tile = new Border
        {
            Width = size + 8,
            Height = size + 24,
            Margin = new Thickness(4),
            Background = new SolidColorBrush(Color.FromRgb(36, 36, 36)),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(4, 4, 4, 2),
            Tag = hero.Id,
            ToolTip = hero.Name,
            Cursor = draggable ? Cursors.Hand : Cursors.Arrow,
            Child = new StackPanel
            {
                Children =
                {
                    new Border
                    {
                        Width = size,
                        Height = size,
                        CornerRadius = new CornerRadius(4),
                        ClipToBounds = true,
                        Child = image
                    },
                    new TextBlock
                    {
                        Text = hero.Name,
                        Foreground = Brushes.White,
                        FontSize = 9,
                        TextAlignment = TextAlignment.Center,
                        TextTrimming = TextTrimming.CharacterEllipsis,
                        Margin = new Thickness(0, 3, 0, 0)
                    }
                }
            }
        };

        if (draggable)
        {
            tile.PreviewMouseLeftButtonDown += (_, e) =>
            {
                _draggingHeroId = hero.Id;
                _heroDragMoved = false;
                _shapeDragStart = e.GetPosition(this);
                tile.CaptureMouse();
                e.Handled = true;
            };
        }

        return tile;
    }

    private void MainWindow_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (_draggingColor is not null && e.LeftButton == MouseButtonState.Pressed)
        {
            var colorPos = e.GetPosition(this);
            if (!_colorDragMoved && (Math.Abs(colorPos.X - _shapeDragStart.X) > 4 || Math.Abs(colorPos.Y - _shapeDragStart.Y) > 4))
            {
                _colorDragMoved = true;
                ShowColorGhost(_draggingColor);
            }

            if (_colorGhost is not null)
            {
                var canvasPos = e.GetPosition(Board);
                _colorGhost.Visibility = Visibility.Visible;
                Canvas.SetLeft(_colorGhost, canvasPos.X + 8);
                Canvas.SetTop(_colorGhost, canvasPos.Y + 8);
            }

            return;
        }

        if (_draggingHeroId is null || e.LeftButton != MouseButtonState.Pressed)
        {
            return;
        }

        var pos = e.GetPosition(this);
        if (!_heroDragMoved && (Math.Abs(pos.X - _shapeDragStart.X) > 4 || Math.Abs(pos.Y - _shapeDragStart.Y) > 4))
        {
            _heroDragMoved = true;
            ShowHeroGhost(_draggingHeroId);
        }

        if (_heroGhost is not null)
        {
            var canvasPos = e.GetPosition(Board);
            _heroGhost.Visibility = Visibility.Visible;
            Canvas.SetLeft(_heroGhost, canvasPos.X + 8);
            Canvas.SetTop(_heroGhost, canvasPos.Y + 8);
        }
    }

    private void MainWindow_LinkPreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (_linkFromId is null || _previewLine is null || e.LeftButton != MouseButtonState.Pressed)
        {
            return;
        }

        Board_LinkMouseMove(sender, e);
    }

    private void FinishLinkDrag(Point dropPoint)
    {
        if (_linkFromId is null)
        {
            return;
        }

        if (IsMouseCaptured)
        {
            ReleaseMouseCapture();
        }

        Board.ReleaseMouseCapture();
        Board.MouseMove -= Board_LinkMouseMove;
        Board.MouseLeftButtonUp -= Board_LinkMouseUp;

        var target = HitTestNode(dropPoint);
        var fromId = _linkFromId;
        var draggedFar = Math.Abs(dropPoint.X - _linkStartPoint.X) > 12 || Math.Abs(dropPoint.Y - _linkStartPoint.Y) > 12;

        _linkFromId = null;
        _previewLine = null;
        Redraw();

        if (target is not null && target.Id != fromId)
        {
            AddEdge(fromId, target.Id);
            Redraw();
            return;
        }

        if (draggedFar)
        {
            Dispatcher.BeginInvoke(() => ShowAddShapeMenu(fromId, dropPoint));
        }
    }

    private void MainWindow_PreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (!HeroSearch.IsKeyboardFocusWithin)
        {
            return;
        }

        if (e.OriginalSource is DependencyObject source && IsDescendantOf(source, HeroSearch))
        {
            return;
        }

        Board.Focus();
        Keyboard.Focus(Board);
    }

    private static bool IsDescendantOf(DependencyObject? source, DependencyObject ancestor)
    {
        while (source is not null)
        {
            if (ReferenceEquals(source, ancestor))
            {
                return true;
            }

            source = VisualTreeHelper.GetParent(source);
        }

        return false;
    }

    private void MainWindow_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_linkFromId is not null)
        {
            FinishLinkDrag(e.GetPosition(Board));
            return;
        }

        if (_draggingColor is not null)
        {
            var color = _draggingColor;
            var colorMoved = _colorDragMoved;
            FinishColorDrag();

            if (colorMoved)
            {
                var node = HitTestNode(e.GetPosition(Board));
                if (node is not null)
                {
                    ApplyColorToNodes([node], color);
                }
                else
                {
                    SetStatus("Drop a color onto a bubble.");
                }
            }
            else if (_selectedNodeIds.Count > 0)
            {
                ApplyColorToNodes(_document.Nodes.Where(n => _selectedNodeIds.Contains(n.Id)), color);
            }
            else
            {
                SetStatus("Select a bubble, then click a color, or drag the color onto a bubble.");
            }

            return;
        }

        if (_draggingHeroId is null)
        {
            return;
        }

        var heroId = _draggingHeroId;
        var moved = _heroDragMoved;
        FinishHeroDrag();

        if (moved)
        {
            var node = HitTestNode(e.GetPosition(Board));
            if (node is not null)
            {
                AddHeroToNode(node, heroId);
            }
            else
            {
                SetStatus("Drop heroes onto a bubble.");
            }
        }
        else if (_selectedNodeIds.Count > 0)
        {
            AddHeroToSelected(heroId);
        }
        else
        {
            SetStatus("Select a bubble, then click a hero, or drag the hero into a bubble.");
        }
    }

    private void ShowHeroGhost(string heroId)
    {
        HideHeroGhost();
        _heroGhost = new Border
        {
            Width = 40,
            Height = 40,
            CornerRadius = new CornerRadius(4),
            ClipToBounds = true,
            IsHitTestVisible = false,
            Opacity = 0.9,
            Child = new Image
            {
                Source = _catalog.GetImage(heroId),
                Stretch = Stretch.UniformToFill
            }
        };
        NodeLayer.Children.Add(_heroGhost);
    }

    private void HideHeroGhost()
    {
        if (_heroGhost is not null)
        {
            NodeLayer.Children.Remove(_heroGhost);
            _heroGhost = null;
        }
    }

    private void FinishHeroDrag()
    {
        Mouse.Capture(null);
        HideHeroGhost();
        _draggingHeroId = null;
        _heroDragMoved = false;
    }

    private void LoadDocument(FlowchartDocument document)
    {
        _document = document;
        _pendingTextUndo = null;
        _moveUndoSnapshot = null;
        if (_document.OpenFolderId is not null && FindNode(_document.OpenFolderId)?.IsFolder != true)
        {
            _document.OpenFolderId = null;
        }

        _selectedNodeIds.Clear();
        _selectedEdgeId = null;
        _connectFromId = null;
        foreach (var node in _document.Nodes)
        {
            FitNode(node);
        }

        NormalizeCanvas();
        Redraw();
    }

    private void Redraw()
    {
        _redrawing = true;
        NodeLayer.Children.Clear();
        EdgeLayer.Children.Clear();
        _nodeViews.Clear();

        foreach (var edge in _document.Edges)
        {
            DrawEdge(edge);
        }

        foreach (var node in VisibleNodes())
        {
            var view = CreateNodeView(node);
            _nodeViews[node.Id] = view;
            NodeLayer.Children.Add(view);
            Canvas.SetLeft(view, node.X);
            Canvas.SetTop(view, node.Y);
        }

        UpdateFolderBar();
        EmptyHint.Visibility = VisibleNodes().Any() ? Visibility.Collapsed : Visibility.Visible;
        Title = string.IsNullOrWhiteSpace(_document.Title) ? "Deadlock Flowchart" : $"{_document.Title} — Deadlock Flowchart";
        _redrawing = false;
    }

    private IEnumerable<FlowNode> VisibleNodes() =>
        _document.Nodes.Where(node => node.ParentFolderId == _document.OpenFolderId);

    private bool IsNodeVisible(FlowNode node) => node.ParentFolderId == _document.OpenFolderId;

    private void UpdateFolderBar()
    {
        if (string.IsNullOrWhiteSpace(_document.OpenFolderId))
        {
            FolderBar.Visibility = Visibility.Collapsed;
            return;
        }

        FolderBar.Visibility = Visibility.Visible;
        FolderPathText.Text = "Folder: " + BuildFolderPath(_document.OpenFolderId);
    }

    private string BuildFolderPath(string folderId)
    {
        var names = new List<string>();
        var current = FindNode(folderId);
        while (current is not null)
        {
            names.Add(current.Text);
            current = FindNode(current.ParentFolderId);
        }

        names.Reverse();
        return "Scene / " + string.Join(" / ", names);
    }

    private FrameworkElement CreateNodeView(FlowNode node)
    {
        var selected = _selectedNodeIds.Contains(node.Id);
        var root = new Grid
        {
            Width = node.Width,
            Height = node.Height,
            Tag = node.Id,
            Cursor = Cursors.SizeAll
        };

        root.Children.Add(CreateShapeVisual(node, selected));

        var content = new StackPanel
        {
            Margin = node.Shape == NodeShape.Diamond ? new Thickness(22, 18, 22, 18) : new Thickness(10, 8, 10, 8),
            VerticalAlignment = VerticalAlignment.Center
        };

        var title = new TextBox
        {
            Text = node.Text,
            Background = Brushes.Transparent,
            Foreground = ContrastBrush(NodeFillColor(node)),
            BorderThickness = new Thickness(0),
            FontWeight = FontWeights.SemiBold,
            FontSize = 13,
            TextAlignment = TextAlignment.Center,
            CaretBrush = ContrastBrush(NodeFillColor(node)),
            Tag = node.Id,
            Padding = new Thickness(2, 0, 2, 0)
        };
        title.TextChanged += NodeTitle_TextChanged;
        title.GotKeyboardFocus += (_, _) =>
        {
            if (!_selectedNodeIds.Contains(node.Id))
            {
                SelectOnly(node.Id);
            }

            _pendingTextUndo ??= SerializeDocument();
        };
        title.LostKeyboardFocus += (_, _) =>
        {
            if (!_redrawing)
            {
                CommitTextUndo();
            }
        };
        title.PreviewMouseLeftButtonDown += (_, e) =>
        {
            if (Keyboard.Modifiers == ModifierKeys.Control)
            {
                ToggleSelection(node.Id);
                e.Handled = true;
                return;
            }

            if (!_selectedNodeIds.Contains(node.Id))
            {
                SelectOnly(node.Id);
            }

            e.Handled = false;
        };
        content.Children.Add(title);

        if (node.IsFolder)
        {
            var count = _document.Nodes.Count(child => child.ParentFolderId == node.Id);
            content.Children.Add(new TextBlock
            {
                Text = count == 1 ? "1 item  ·  double-click to open" : $"{count} items  ·  double-click to open",
                Foreground = ContrastBrush(NodeFillColor(node)),
                FontSize = 11,
                TextAlignment = TextAlignment.Center,
                Margin = new Thickness(0, 4, 0, 0)
            });
        }
        else if (node.HeroIds.Count > 0)
        {
            var heroes = new WrapPanel
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 6, 0, 0)
            };
            foreach (var heroId in node.HeroIds)
            {
                heroes.Children.Add(CreateNodeHero(node.Id, heroId));
            }
            content.Children.Add(heroes);
        }

        root.Children.Add(content);

        if (selected && _selectedNodeIds.Count == 1)
        {
            AddHandle(root, node, HorizontalAlignment.Center, VerticalAlignment.Top, 0, -6);
            AddHandle(root, node, HorizontalAlignment.Right, VerticalAlignment.Center, 6, 0);
            AddHandle(root, node, HorizontalAlignment.Center, VerticalAlignment.Bottom, 0, 6);
            AddHandle(root, node, HorizontalAlignment.Left, VerticalAlignment.Center, -6, 0);
        }

        root.AllowDrop = true;
        root.Drop += Node_Drop;
        root.DragOver += Node_DragOver;
        root.MouseLeftButtonDown += Node_MouseLeftButtonDown;
        root.MouseMove += Node_MouseMove;
        root.MouseLeftButtonUp += Node_MouseLeftButtonUp;
        root.MouseRightButtonDown += Node_MouseRightButtonDown;
        root.MouseRightButtonUp += Node_MouseRightButtonUp;
        return root;
    }

    private UIElement CreateShapeVisual(FlowNode node, bool selected)
    {
        var fillColor = NodeFillColor(node);
        var fill = new SolidColorBrush(fillColor);
        var stroke = selected
            ? new SolidColorBrush(Color.FromRgb(120, 196, 255))
            : new SolidColorBrush(Darken(fillColor));
        var thickness = selected ? 3 : 2;

        if (node.IsFolder)
        {
            return new Border
            {
                Background = fill,
                BorderBrush = stroke,
                BorderThickness = new Thickness(thickness),
                CornerRadius = new CornerRadius(10)
            };
        }

        if (node.Shape == NodeShape.Diamond)
        {
            return new Polygon
            {
                Points =
                [
                    new Point(node.Width / 2, 2),
                    new Point(node.Width - 2, node.Height / 2),
                    new Point(node.Width / 2, node.Height - 2),
                    new Point(2, node.Height / 2)
                ],
                Fill = fill,
                Stroke = stroke,
                StrokeThickness = thickness
            };
        }

        var radius = node.Shape switch
        {
            NodeShape.Bubble => Math.Min(node.Height, node.Width) / 2,
            NodeShape.Circle => Math.Min(node.Height, node.Width) / 2,
            NodeShape.RoundedRect => 12,
            _ => 2
        };

        return new Border
        {
            Background = fill,
            BorderBrush = stroke,
            BorderThickness = new Thickness(thickness),
            CornerRadius = new CornerRadius(radius)
        };
    }

    private Border CreateNodeHero(string nodeId, string heroId)
    {
        var hero = _catalog.Get(heroId);
        var image = new Image
        {
            Source = _catalog.GetImage(heroId),
            Width = 34,
            Height = 34,
            Stretch = Stretch.UniformToFill
        };

        var border = new Border
        {
            Width = 36,
            Height = 36,
            Margin = new Thickness(3, 0, 3, 3),
            CornerRadius = new CornerRadius(4),
            BorderBrush = new SolidColorBrush(Color.FromRgb(70, 36, 10)),
            BorderThickness = new Thickness(1),
            ClipToBounds = true,
            Child = image,
            Tag = $"{nodeId}|{heroId}",
            ToolTip = hero is null ? heroId : $"{hero.Name} — right-click to remove",
            Cursor = Cursors.Hand
        };
        border.MouseRightButtonDown += NodeHero_MouseRightButtonDown;
        border.MouseRightButtonUp += NodeHero_MouseRightButtonUp;
        return border;
    }

    private void AddHandle(Grid root, FlowNode node, HorizontalAlignment h, VerticalAlignment v, double dx, double dy)
    {
        var handle = new Ellipse
        {
            Width = 16,
            Height = 16,
            Fill = new SolidColorBrush(Color.FromRgb(120, 196, 255)),
            Stroke = Brushes.White,
            StrokeThickness = 1,
            HorizontalAlignment = h,
            VerticalAlignment = v,
            Margin = new Thickness(dx, dy, -dx, -dy),
            Cursor = Cursors.Cross,
            Tag = node.Id
        };
        handle.MouseLeftButtonDown += Handle_MouseLeftButtonDown;
        root.Children.Add(handle);
    }

    private void DrawEdge(FlowEdge edge)
    {
        var from = _document.Nodes.FirstOrDefault(n => n.Id == edge.FromId);
        var to = _document.Nodes.FirstOrDefault(n => n.Id == edge.ToId);
        if (from is null || to is null || !IsNodeVisible(from) || !IsNodeVisible(to))
        {
            return;
        }

        var start = GetEdgePoint(from, to);
        var end = GetEdgePoint(to, from);
        var selected = edge.Id == _selectedEdgeId;
        var brush = selected
            ? new SolidColorBrush(Color.FromRgb(120, 196, 255))
            : new SolidColorBrush(Color.FromRgb(210, 210, 210));

        var line = new Line
        {
            X1 = start.X,
            Y1 = start.Y,
            X2 = end.X,
            Y2 = end.Y,
            Stroke = brush,
            StrokeThickness = selected ? 3 : 2,
            Tag = edge.Id,
            Cursor = Cursors.Hand
        };
        line.MouseLeftButtonDown += Edge_MouseLeftButtonDown;
        EdgeLayer.IsHitTestVisible = true;
        EdgeLayer.Children.Add(line);
        EdgeLayer.Children.Add(CreateArrowHead(start, end, brush));
    }

    private static Polygon CreateArrowHead(Point start, Point end, Brush brush)
    {
        var dx = end.X - start.X;
        var dy = end.Y - start.Y;
        var length = Math.Max(1, Math.Sqrt(dx * dx + dy * dy));
        dx /= length;
        dy /= length;
        const double size = 10;
        var left = new Point(end.X - dx * size - dy * size * 0.55, end.Y - dy * size + dx * size * 0.55);
        var right = new Point(end.X - dx * size + dy * size * 0.55, end.Y - dy * size - dx * size * 0.55);
        return new Polygon
        {
            Points = [end, left, right],
            Fill = brush,
            IsHitTestVisible = false
        };
    }

    private static Point GetEdgePoint(FlowNode from, FlowNode toward)
    {
        var fromCenter = new Point(from.X + from.Width / 2, from.Y + from.Height / 2);
        var toCenter = new Point(toward.X + toward.Width / 2, toward.Y + toward.Height / 2);
        var dx = toCenter.X - fromCenter.X;
        var dy = toCenter.Y - fromCenter.Y;
        if (Math.Abs(dx) < 0.01 && Math.Abs(dy) < 0.01)
        {
            return fromCenter;
        }

        var hw = from.Width / 2;
        var hh = from.Height / 2;
        var scale = 1.0 / Math.Max(Math.Abs(dx) / hw, Math.Abs(dy) / hh);
        return new Point(fromCenter.X + dx * scale, fromCenter.Y + dy * scale);
    }

    private void FitNode(FlowNode node)
    {
        if (node.IsFolder)
        {
            node.Width = Math.Max(168, node.Text.Length * 8.2 + 36);
            node.Height = 78;
            return;
        }

        var heroRows = node.HeroIds.Count == 0 ? 0 : (int)Math.Ceiling(node.HeroIds.Count / 4.0);
        var textWidth = Math.Max(90, node.Text.Length * 8.2 + 28);
        var heroesWidth = node.HeroIds.Count == 0 ? 0 : Math.Min(4, node.HeroIds.Count) * 42 + 20;
        var width = Math.Max(textWidth, heroesWidth);
        var height = 42 + heroRows * 42;

        switch (node.Shape)
        {
            case NodeShape.Circle:
                var size = Math.Max(width, height + 16);
                node.Width = size;
                node.Height = size;
                break;
            case NodeShape.Diamond:
                node.Width = Math.Max(width + 36, 150);
                node.Height = Math.Max(height + 36, 120);
                break;
            case NodeShape.Bubble:
                node.Width = Math.Max(width, 132);
                node.Height = Math.Max(height, 64);
                break;
            default:
                node.Width = Math.Max(width, 140);
                node.Height = Math.Max(height, 70);
                break;
        }
    }

    private void SelectNode(string? nodeId) => SelectOnly(nodeId);

    private void SelectOnly(string? nodeId)
    {
        _selectedNodeIds.Clear();
        if (nodeId is not null)
        {
            _selectedNodeIds.Add(nodeId);
        }

        _selectedEdgeId = null;
        RefreshSelectionVisuals();
    }

    private void ToggleSelection(string nodeId)
    {
        if (!_selectedNodeIds.Add(nodeId))
        {
            _selectedNodeIds.Remove(nodeId);
        }

        _selectedEdgeId = null;
        RefreshSelectionVisuals();
        SetStatus(SelectionStatus());
    }

    private void SetSelection(IEnumerable<string> nodeIds, bool redraw = true)
    {
        _selectedNodeIds.Clear();
        foreach (var id in nodeIds)
        {
            _selectedNodeIds.Add(id);
        }

        _selectedEdgeId = null;
        if (redraw)
        {
            RefreshSelectionVisuals();
        }
        else
        {
            UpdateSelectionBorders();
        }
    }

    private string SelectionStatus()
    {
        return _selectedNodeIds.Count switch
        {
            0 => "Drag on empty canvas to box-select bubbles.",
            1 => "1 bubble selected. Drag to move, Delete to remove, or edit its text.",
            _ => $"{_selectedNodeIds.Count} bubbles selected. Drag to move them together, Edit text, or Delete."
        };
    }

    private void RefreshSelectionVisuals()
    {
        UpdateSelectionBorders();
        Redraw();
    }

    private void UpdateSelectionBorders()
    {
        foreach (var node in _document.Nodes)
        {
            if (_nodeViews.TryGetValue(node.Id, out var view) && view is Grid grid)
            {
                var selected = _selectedNodeIds.Contains(node.Id);
                if (grid.Children[0] is Border border)
                {
                    border.BorderBrush = selected
                        ? new SolidColorBrush(Color.FromRgb(120, 196, 255))
                        : new SolidColorBrush(Darken(NodeFillColor(node)));
                    border.BorderThickness = new Thickness(selected ? 3 : 2);
                }
                else if (grid.Children[0] is Polygon polygon)
                {
                    polygon.Stroke = selected
                        ? new SolidColorBrush(Color.FromRgb(120, 196, 255))
                        : new SolidColorBrush(Darken(NodeFillColor(node)));
                    polygon.StrokeThickness = selected ? 3 : 2;
                }
            }
        }
    }

    private FlowNode? FindNode(string? id) =>
        id is null ? null : _document.Nodes.FirstOrDefault(n => n.Id == id);

    private FlowNode? HitTestNode(Point canvasPoint)
    {
        var visible = VisibleNodes().ToList();
        for (var i = visible.Count - 1; i >= 0; i--)
        {
            var node = visible[i];
            if (canvasPoint.X >= node.X && canvasPoint.X <= node.X + node.Width &&
                canvasPoint.Y >= node.Y && canvasPoint.Y <= node.Y + node.Height)
            {
                return node;
            }
        }

        return null;
    }

    private void AddNode(NodeShape shape, Point canvasPoint)
    {
        PushUndo();
        var node = new FlowNode
        {
            Shape = shape,
            Text = shape == NodeShape.Bubble ? "New bubble" : "New shape",
            ParentFolderId = _document.OpenFolderId,
            X = Math.Max(10, canvasPoint.X - 70),
            Y = Math.Max(10, canvasPoint.Y - 36)
        };
        FitNode(node);
        _document.Nodes.Add(node);
        GrowCanvasForNode(node);
        _pendingShape = null;
        SelectNode(node.Id);
        SetStatus("Bubble added. Double-click the text to rename it, then drag heroes in.");
    }

    private void AddHeroToNode(FlowNode node, string heroId)
    {
        if (!node.HeroIds.Contains(heroId))
        {
            PushUndo();
            node.HeroIds.Add(heroId);
            FitNode(node);
            Redraw();
            if (_selectedNodeIds.Count <= 1)
            {
                SelectOnly(node.Id);
            }
            else
            {
                Redraw();
            }

            var hero = _catalog.Get(heroId);
            SetStatus($"Added {hero?.Name ?? heroId} to \"{node.Text}\".");
        }
    }

    private void AddHeroToSelected(string heroId)
    {
        var added = 0;
        var targets = _document.Nodes.Where(n => _selectedNodeIds.Contains(n.Id) && !n.HeroIds.Contains(heroId)).ToList();
        if (targets.Count > 0)
        {
            PushUndo();
        }

        foreach (var node in targets)
        {
            if (!node.HeroIds.Contains(heroId))
            {
                node.HeroIds.Add(heroId);
                FitNode(node);
                added++;
            }
        }

        if (added > 0)
        {
            Redraw();
            var hero = _catalog.Get(heroId);
            SetStatus($"Added {hero?.Name ?? heroId} to {added} selected bubble{(added == 1 ? "" : "s")}.");
        }
    }

    private void SetStatus(string text) => StatusText.Text = text;

    private Point GetCanvasPoint(DragEventArgs e) => e.GetPosition(Board);
    private Point GetCanvasPoint(MouseEventArgs e) => e.GetPosition(Board);

    private void ShapesButton_Click(object sender, RoutedEventArgs e)
    {
        ShapesPanel.Visibility = ShapesPanel.Visibility == Visibility.Visible
            ? Visibility.Collapsed
            : Visibility.Visible;
        SetStatus(ShapesPanel.Visibility == Visibility.Visible
            ? "Click a shape to add it, or drag the shape onto the board."
            : "Shapes hidden.");
    }

    private void ColorsButton_Click(object sender, RoutedEventArgs e)
    {
        ColorsPanel.Visibility = ColorsPanel.Visibility == Visibility.Visible
            ? Visibility.Collapsed
            : Visibility.Visible;
        SetStatus(ColorsPanel.Visibility == Visibility.Visible
            ? "Click a color to paint selected bubbles, or drag a circle onto a bubble."
            : "Colors hidden.");
    }

    private void ShapePick_Click(object sender, RoutedEventArgs e)
    {
        if (ConsumeShapeDragClick())
        {
            return;
        }

        if (sender is Button button && Enum.TryParse<NodeShape>(button.Tag?.ToString(), out var shape))
        {
            AddNode(shape, GetViewportCenter());
        }
    }

    private Point GetViewportCenter()
    {
        var x = (BoardScroll.HorizontalOffset + Math.Max(BoardScroll.ViewportWidth, 200) / 2) / _zoom;
        var y = (BoardScroll.VerticalOffset + Math.Max(BoardScroll.ViewportHeight, 200) / 2) / _zoom;
        return new Point(x, y);
    }

    private void FitToContent()
    {
        var bounds = GetContentBounds();
        var viewW = BoardScroll.ViewportWidth;
        var viewH = BoardScroll.ViewportHeight;
        if (viewW <= 0 || viewH <= 0 || bounds.Width <= 0 || bounds.Height <= 0)
        {
            return;
        }

        _zoom = Math.Clamp(Math.Min(viewW / bounds.Width, viewH / bounds.Height) * 0.94, 0.5, 1.0);
        Board.LayoutTransform = new ScaleTransform(_zoom, _zoom);
        BoardScroll.ScrollToHorizontalOffset(Math.Max(0, bounds.X * _zoom - 12));
        BoardScroll.ScrollToVerticalOffset(Math.Max(0, bounds.Y * _zoom - 12));
    }

    private void Shape_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _shapeButtonPressed = true;
        _shapeButtonDragStart = e.GetPosition(this);
        _suppressShapeClick = false;
    }

    private void Shape_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (!_shapeButtonPressed || e.LeftButton != MouseButtonState.Pressed || sender is not Button button)
        {
            return;
        }

        var pos = e.GetPosition(this);
        if (Math.Abs(pos.X - _shapeButtonDragStart.X) < 5 && Math.Abs(pos.Y - _shapeButtonDragStart.Y) < 5)
        {
            return;
        }

        _shapeButtonPressed = false;
        _suppressShapeClick = true;
        var data = new DataObject(ShapeDragFormat, button.Tag?.ToString() ?? "Bubble");
        DragDrop.DoDragDrop(button, data, DragDropEffects.Copy);
        Dispatcher.BeginInvoke(() => _suppressShapeClick = false);
    }

    private bool ConsumeShapeDragClick()
    {
        _shapeButtonPressed = false;
        if (!_suppressShapeClick)
        {
            return false;
        }

        _suppressShapeClick = false;
        return true;
    }

    private void HeroSearch_TextChanged(object sender, TextChangedEventArgs e)
    {
        BuildHeroPalette(HeroSearch.Text.Trim());
    }

    private void Board_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(HeroDragFormat) || e.Data.GetDataPresent(ShapeDragFormat)
            ? DragDropEffects.Copy
            : DragDropEffects.None;
        e.Handled = true;
    }

    private void Board_Drop(object sender, DragEventArgs e)
    {
        var point = GetCanvasPoint(e);
        if (e.Data.GetDataPresent(ShapeDragFormat))
        {
            var shapeName = e.Data.GetData(ShapeDragFormat)?.ToString();
            if (string.Equals(shapeName, "Folder", StringComparison.OrdinalIgnoreCase))
            {
                AddFolder(point);
                e.Handled = true;
                return;
            }

            if (Enum.TryParse<NodeShape>(shapeName, out var shape))
            {
                AddNode(shape, point);
                e.Handled = true;
                return;
            }
        }

        if (e.Data.GetDataPresent(HeroDragFormat) && e.Data.GetData(HeroDragFormat) is string heroId)
        {
            var node = HitTestNode(point);
            if (node is not null)
            {
                AddHeroToNode(node, heroId);
            }
            else
            {
                SetStatus("Drop heroes onto a bubble.");
            }
            e.Handled = true;
        }
    }

    private void Node_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(HeroDragFormat) || e.Data.GetDataPresent(ShapeDragFormat)
            ? DragDropEffects.Copy
            : DragDropEffects.None;
        e.Handled = true;
    }

    private void Node_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(ShapeDragFormat))
        {
            Board_Drop(Board, e);
            return;
        }

        if (sender is FrameworkElement element &&
            element.Tag is string nodeId &&
            e.Data.GetDataPresent(HeroDragFormat) &&
            e.Data.GetData(HeroDragFormat) is string heroId)
        {
            var node = FindNode(nodeId);
            if (node is not null)
            {
                AddHeroToNode(node, heroId);
            }
            e.Handled = true;
        }
    }

    private void Board_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is not Canvas)
        {
            return;
        }

        var point = GetCanvasPoint(e);
        if (_pendingShape is NodeShape shape)
        {
            AddNode(shape, point);
            e.Handled = true;
            return;
        }

        _connectFromId = null;
        if (Keyboard.Modifiers != ModifierKeys.Control && Keyboard.Modifiers != ModifierKeys.Shift)
        {
            _selectedNodeIds.Clear();
            _selectedEdgeId = null;
            UpdateSelectionBorders();
        }

        StartMarquee(point);
        e.Handled = true;
    }

    private void StartMarquee(Point point)
    {
        _marqueeActive = true;
        _marqueeStart = point;
        _marqueeBaseSelection = [.. _selectedNodeIds];
        _marqueeRect = new Rectangle
        {
            Stroke = new SolidColorBrush(Color.FromRgb(0, 120, 215)),
            StrokeThickness = 1,
            Fill = new SolidColorBrush(Color.FromArgb(70, 0, 90, 158)),
            IsHitTestVisible = false
        };
        SelectionLayer.Children.Clear();
        SelectionLayer.Children.Add(_marqueeRect);
        UpdateMarquee(point);
        Board.CaptureMouse();
    }

    private void Board_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_marqueeActive || e.LeftButton != MouseButtonState.Pressed)
        {
            return;
        }

        UpdateMarquee(GetCanvasPoint(e));
    }

    private void Board_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_marqueeActive)
        {
            return;
        }

        FinishMarquee();
        e.Handled = true;
    }

    private void UpdateMarquee(Point current)
    {
        if (_marqueeRect is null)
        {
            return;
        }

        var rect = NormalizeRect(_marqueeStart, current);
        Canvas.SetLeft(_marqueeRect, rect.X);
        Canvas.SetTop(_marqueeRect, rect.Y);
        _marqueeRect.Width = Math.Max(1, rect.Width);
        _marqueeRect.Height = Math.Max(1, rect.Height);

        var hits = VisibleNodes()
            .Where(node => rect.IntersectsWith(new Rect(node.X, node.Y, node.Width, node.Height)))
            .Select(node => node.Id);

        if (Keyboard.Modifiers == ModifierKeys.Control || Keyboard.Modifiers == ModifierKeys.Shift)
        {
            SetSelection(_marqueeBaseSelection.Concat(hits).Distinct(), redraw: false);
        }
        else
        {
            SetSelection(hits, redraw: false);
        }
    }

    private void FinishMarquee()
    {
        _marqueeActive = false;
        Board.ReleaseMouseCapture();
        SelectionLayer.Children.Clear();
        _marqueeRect = null;
        RefreshSelectionVisuals();
        SetStatus(SelectionStatus());
    }

    private static Rect NormalizeRect(Point a, Point b)
    {
        var x = Math.Min(a.X, b.X);
        var y = Math.Min(a.Y, b.Y);
        return new Rect(x, y, Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));
    }

    private void Node_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement element || element.Tag is not string nodeId)
        {
            return;
        }

        if (e.OriginalSource is TextBox || e.OriginalSource is Ellipse)
        {
            return;
        }

        if (_connectMode)
        {
            HandleConnectClick(nodeId);
            e.Handled = true;
            return;
        }

        if (e.ClickCount == 2 && FindNode(nodeId)?.IsFolder == true)
        {
            OpenFolder(nodeId);
            e.Handled = true;
            return;
        }

        if (Keyboard.Modifiers == ModifierKeys.Control)
        {
            ToggleSelection(nodeId);
            e.Handled = true;
            return;
        }

        if (!_selectedNodeIds.Contains(nodeId))
        {
            SelectOnly(nodeId);
        }

        if (!_nodeViews.TryGetValue(nodeId, out var view))
        {
            return;
        }

        _dragNode = view;
        _dragOffset = e.GetPosition(view);
        _dragStartCanvas = e.GetPosition(Board);
        _dragStartPositions.Clear();
        foreach (var selectedId in _selectedNodeIds)
        {
            var selectedNode = FindNode(selectedId);
            if (selectedNode is not null)
            {
                _dragStartPositions[selectedId] = new Point(selectedNode.X, selectedNode.Y);
            }
        }

        _draggingNode = true;
        _moveUndoSnapshot = SerializeDocument();
        _moveStartParents = _selectedNodeIds.ToDictionary(id => id, id => FindNode(id)?.ParentFolderId);
        view.CaptureMouse();
        e.Handled = true;
    }

    private void Node_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_draggingNode || _dragNode is null || e.LeftButton != MouseButtonState.Pressed)
        {
            return;
        }

        var pos = e.GetPosition(Board);
        var dx = pos.X - _dragStartCanvas.X;
        var dy = pos.Y - _dragStartCanvas.Y;

        foreach (var pair in _dragStartPositions)
        {
            var node = FindNode(pair.Key);
            if (node is null || !_nodeViews.TryGetValue(pair.Key, out var view))
            {
                continue;
            }

            node.X = pair.Value.X + dx;
            node.Y = pair.Value.Y + dy;
        }

        var shift = GrowCanvasForSelection(redraw: false);
        if (shift.X != 0 || shift.Y != 0)
        {
            _dragStartCanvas = new Point(_dragStartCanvas.X + shift.X, _dragStartCanvas.Y + shift.Y);
            foreach (var id in _dragStartPositions.Keys.ToList())
            {
                var start = _dragStartPositions[id];
                _dragStartPositions[id] = new Point(start.X + shift.X, start.Y + shift.Y);
            }
        }

        foreach (var node in _document.Nodes)
        {
            if (_nodeViews.TryGetValue(node.Id, out var view))
            {
                Canvas.SetLeft(view, node.X);
                Canvas.SetTop(view, node.Y);
            }
        }

        RedrawEdgesOnly();
    }

    private void Node_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_dragNode is not null)
        {
            _dragNode.ReleaseMouseCapture();
        }

        if (_draggingNode)
        {
            TryDropSelectionIntoFolder(e.GetPosition(Board));
            CommitMoveUndo();
        }

        _draggingNode = false;
        _dragNode = null;
        _dragStartPositions.Clear();
        _moveUndoSnapshot = null;
        _moveStartParents = null;
    }

    private void Node_MouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (IsNodeHeroSource(e.OriginalSource as DependencyObject))
        {
            return;
        }

        if (sender is FrameworkElement element && element.Tag is string nodeId)
        {
            if (!_selectedNodeIds.Contains(nodeId))
            {
                SelectOnly(nodeId);
            }

            SetStatus(SelectionStatus());
        }
    }

    private void Node_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_ignoreNextNodeContextMenu || IsNodeHeroSource(e.OriginalSource as DependencyObject))
        {
            _ignoreNextNodeContextMenu = false;
            e.Handled = true;
            return;
        }

        if (sender is FrameworkElement element && element.Tag is string nodeId)
        {
            ShowNodeContextMenu(FindNode(nodeId), e.GetPosition(this));
            e.Handled = true;
        }
    }

    private void Handle_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement handle || handle.Tag is not string nodeId)
        {
            return;
        }

        _linkFromId = nodeId;
        _linkStartPoint = e.GetPosition(Board);
        _previewLine = new Line
        {
            Stroke = new SolidColorBrush(Color.FromRgb(120, 196, 255)),
            StrokeThickness = 2,
            StrokeDashArray = [4, 3]
        };
        var node = FindNode(nodeId);
        if (node is not null)
        {
            _previewLine.X1 = node.X + node.Width / 2;
            _previewLine.Y1 = node.Y + node.Height / 2;
            _previewLine.X2 = _previewLine.X1;
            _previewLine.Y2 = _previewLine.Y1;
        }

        EdgeLayer.Children.Add(_previewLine);
        CaptureMouse();
        e.Handled = true;
    }

    private void Board_LinkMouseMove(object sender, MouseEventArgs e)
    {
        if (_previewLine is null)
        {
            return;
        }

        var pos = GetCanvasPoint(e);
        _previewLine.X2 = pos.X;
        _previewLine.Y2 = pos.Y;
    }

    private void Board_LinkMouseUp(object sender, MouseButtonEventArgs e)
    {
        FinishLinkDrag(GetCanvasPoint(e));
    }

    private void HandleConnectClick(string nodeId)
    {
        if (_connectFromId is null)
        {
            _connectFromId = nodeId;
            SelectNode(nodeId);
            SetStatus("Click the bubble you want to connect to.");
            return;
        }

        if (_connectFromId != nodeId)
        {
            AddEdge(_connectFromId, nodeId);
        }

        _connectFromId = null;
        _connectMode = false;
        ConnectButton.Content = "Connect";
        Redraw();
    }

    private void AddEdge(string fromId, string toId)
    {
        if (_document.Edges.Any(edge => edge.FromId == fromId && edge.ToId == toId))
        {
            SetStatus("Those bubbles are already connected.");
            return;
        }

        PushUndo();
        _document.Edges.Add(new FlowEdge { FromId = fromId, ToId = toId });
        SetStatus("Connected bubbles.");
    }

    private void Edge_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is Line line && line.Tag is string edgeId)
        {
            _selectedEdgeId = edgeId;
            _selectedNodeIds.Clear();
            Redraw();
            SetStatus("Arrow selected. Press Delete to remove it.");
            e.Handled = true;
        }
    }

    private void NodeTitle_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (sender is not TextBox box || box.Tag is not string nodeId)
        {
            return;
        }

        var node = FindNode(nodeId);
        if (node is null)
        {
            return;
        }

        node.Text = box.Text;
        var oldWidth = node.Width;
        var oldHeight = node.Height;
        FitNode(node);
        if (Math.Abs(oldWidth - node.Width) > 1 || Math.Abs(oldHeight - node.Height) > 1)
        {
            var caret = box.CaretIndex;
            Redraw();
            if (_selectedNodeIds.Count <= 1)
            {
                SelectOnly(node.Id);
            }
            else
            {
                Redraw();
            }

            if (_nodeViews.TryGetValue(node.Id, out var view) &&
                view is Grid grid &&
                grid.Children.OfType<StackPanel>().FirstOrDefault()?.Children.OfType<TextBox>().FirstOrDefault() is TextBox title)
            {
                title.Focus();
                title.CaretIndex = Math.Min(caret, title.Text.Length);
            }
        }
    }

    private void MainWindow_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (!IsNodeHeroSource(e.OriginalSource as DependencyObject))
        {
            _ignoreNextNodeContextMenu = false;
        }
    }

    private void MainWindow_PreviewMouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_ignoreNextNodeContextMenu)
        {
            return;
        }

        _ignoreNextNodeContextMenu = false;
        e.Handled = true;
    }

    private static bool IsNodeHeroSource(DependencyObject? source)
    {
        while (source is not null)
        {
            if (source is FrameworkElement element && element.Tag is string tag && tag.Contains('|'))
            {
                return true;
            }

            source = VisualTreeHelper.GetParent(source);
        }

        return false;
    }

    private void NodeHero_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        _ignoreNextNodeContextMenu = true;
        e.Handled = true;
    }

    private void NodeHero_MouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        _ignoreNextNodeContextMenu = true;
        if (sender is FrameworkElement element && element.Tag is string tag)
        {
            var parts = tag.Split('|');
            if (parts.Length == 2)
            {
                var node = FindNode(parts[0]);
                if (node is not null)
                {
                    PushUndo();
                    node.HeroIds.Remove(parts[1]);
                    FitNode(node);
                    Redraw();
                    if (_selectedNodeIds.Count <= 1)
                    {
                        SelectOnly(node.Id);
                    }

                    SetStatus("Removed hero from bubble.");
                }
            }
        }

        e.Handled = true;
    }

    private void RedrawEdgesOnly()
    {
        EdgeLayer.Children.Clear();
        foreach (var edge in _document.Edges)
        {
            DrawEdge(edge);
        }
    }

    private void Connect_Click(object sender, RoutedEventArgs e)
    {
        _connectMode = !_connectMode;
        _connectFromId = null;
        ConnectButton.Content = _connectMode ? "Connecting..." : "Connect";
        SetStatus(_connectMode
            ? "Connect mode: click the first bubble, then the second."
            : "Connect mode off. You can also drag the blue handles on a selected bubble.");
    }

    private void Delete_Click(object sender, RoutedEventArgs e) => DeleteSelection();

    private void EditText_Click(object sender, RoutedEventArgs e) => EditSelectedText();

    private void EditSelectedText()
    {
        if (_selectedNodeIds.Count == 0)
        {
            SetStatus("Select one or more bubbles first, then click Edit text.");
            return;
        }

        var selected = _document.Nodes.Where(n => _selectedNodeIds.Contains(n.Id)).ToList();
        var initial = selected.Count == 1 ? selected[0].Text : selected[0].Text;
        var prompt = selected.Count == 1
            ? "Edit bubble text"
            : $"Edit text for {selected.Count} selected bubbles";
        var next = PromptForText(prompt, initial);
        if (next is null)
        {
            return;
        }

        PushUndo();
        foreach (var node in selected)
        {
            node.Text = next;
            FitNode(node);
        }

        Redraw();
        SetStatus(selected.Count == 1
            ? "Updated bubble text."
            : $"Updated text on {selected.Count} bubbles.");
    }

    private string? PromptForText(string title, string initial)
    {
        var dialog = new Window
        {
            Title = title,
            Width = 380,
            Height = 160,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = this,
            Background = new SolidColorBrush(Color.FromRgb(27, 27, 27)),
            Foreground = Brushes.White,
            ResizeMode = ResizeMode.NoResize
        };

        var box = new TextBox
        {
            Text = initial,
            Margin = new Thickness(16, 16, 16, 8),
            Padding = new Thickness(8, 6, 8, 6),
            Background = new SolidColorBrush(Color.FromRgb(36, 36, 36)),
            Foreground = Brushes.White,
            CaretBrush = Brushes.White,
            BorderBrush = new SolidColorBrush(Color.FromRgb(70, 70, 70))
        };
        var ok = new Button { Content = "OK", Width = 80, Margin = new Thickness(0, 0, 8, 0), IsDefault = true };
        var cancel = new Button { Content = "Cancel", Width = 80, IsCancel = true };
        string? result = null;
        ok.Click += (_, _) =>
        {
            result = box.Text;
            dialog.DialogResult = true;
        };

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(16, 8, 16, 16)
        };
        buttons.Children.Add(ok);
        buttons.Children.Add(cancel);

        var layout = new DockPanel();
        DockPanel.SetDock(buttons, Dock.Bottom);
        layout.Children.Add(buttons);
        layout.Children.Add(box);
        dialog.Content = layout;
        box.SelectAll();
        box.Focus();
        return dialog.ShowDialog() == true ? result : null;
    }

    private void DeleteSelection()
    {
        if (_selectedEdgeId is not null)
        {
            PushUndo();
            _document.Edges.RemoveAll(edge => edge.Id == _selectedEdgeId);
            _selectedEdgeId = null;
            Redraw();
            SetStatus("Deleted arrow.");
            return;
        }

        if (_selectedNodeIds.Count > 0)
        {
            PushUndo();
            var ids = _selectedNodeIds.ToHashSet();
            foreach (var folderId in ids.ToList())
            {
                var folder = FindNode(folderId);
                if (folder?.IsFolder == true)
                {
                    foreach (var child in _document.Nodes.Where(n => n.ParentFolderId == folderId))
                    {
                        child.ParentFolderId = folder.ParentFolderId;
                    }

                    if (_document.OpenFolderId == folderId)
                    {
                        _document.OpenFolderId = folder.ParentFolderId;
                    }
                }
            }

            _document.Edges.RemoveAll(edge => ids.Contains(edge.FromId) || ids.Contains(edge.ToId));
            _document.Nodes.RemoveAll(node => ids.Contains(node.Id));
            var count = ids.Count;
            _selectedNodeIds.Clear();
            Redraw();
            SetStatus(count == 1 ? "Deleted item." : $"Deleted {count} items.");
        }
    }

    private void New_Click(object sender, RoutedEventArgs e)
    {
        PushUndo();
        LoadDocument(new FlowchartDocument { Title = "Untitled flowchart" });
        SetStatus("Blank canvas. Click Shapes to add your first bubble.");
    }

    private void Example_Click(object sender, RoutedEventArgs e)
    {
        PushUndo();
        LoadDocument(SampleChart.Create());
        Dispatcher.BeginInvoke(FitToContent, System.Windows.Threading.DispatcherPriority.Loaded);
        SetStatus("Example chart loaded.");
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog
        {
            Filter = "Deadlock flowchart (*.dlflow)|*.dlflow|JSON (*.json)|*.json",
            FileName = "deadlock-flowchart.dlflow"
        };
        if (dialog.ShowDialog(this) == true)
        {
            File.WriteAllText(dialog.FileName, JsonSerializer.Serialize(_document, _jsonOptions));
            SetStatus($"Saved {IOPath.GetFileName(dialog.FileName)}.");
        }
    }

    private void Load_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Filter = "Deadlock flowchart (*.dlflow;*.json)|*.dlflow;*.json|All files (*.*)|*.*"
        };
        if (dialog.ShowDialog(this) == true)
        {
            var json = File.ReadAllText(dialog.FileName);
            var document = JsonSerializer.Deserialize<FlowchartDocument>(json, _jsonOptions);
            if (document is not null)
            {
                PushUndo();
                LoadDocument(document);
                SetStatus($"Loaded {IOPath.GetFileName(dialog.FileName)}.");
            }
        }
    }

    private void Export_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog
        {
            Filter = "PNG image (*.png)|*.png",
            FileName = "deadlock-flowchart.png"
        };
        if (dialog.ShowDialog(this) != true)
        {
            return;
        }

        var bounds = GetContentBounds();
        var width = Math.Max(1, (int)Math.Ceiling(bounds.Width));
        var height = Math.Max(1, (int)Math.Ceiling(bounds.Height));
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            var brush = new VisualBrush(Board)
            {
                Viewbox = bounds,
                ViewboxUnits = BrushMappingMode.Absolute,
                Stretch = Stretch.Fill
            };
            dc.DrawRectangle(brush, null, new Rect(0, 0, width, height));
        }

        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(dialog.FileName);
        encoder.Save(stream);
        SetStatus($"Exported {IOPath.GetFileName(dialog.FileName)}.");
    }

    private Rect GetContentBounds()
    {
        var visible = VisibleNodes().ToList();
        if (visible.Count == 0)
        {
            return new Rect(0, 0, 800, 500);
        }

        var minX = visible.Min(n => n.X) - 40;
        var minY = visible.Min(n => n.Y) - 40;
        var maxX = visible.Max(n => n.X + n.Width) + 40;
        var maxY = visible.Max(n => n.Y + n.Height) + 40;
        return new Rect(Math.Max(0, minX), Math.Max(0, minY), Math.Max(200, maxX - minX), Math.Max(200, maxY - minY));
    }

    private void MainWindow_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Delete && Keyboard.FocusedElement is not TextBox)
        {
            DeleteSelection();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            _pendingShape = null;
            _connectMode = false;
            _connectFromId = null;
            ConnectButton.Content = "Connect";
            if (_marqueeActive)
            {
                FinishMarquee();
            }

            SelectOnly(null);
        }
        else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.A && Keyboard.FocusedElement is not TextBox)
        {
            SetSelection(VisibleNodes().Select(n => n.Id));
            SetStatus(SelectionStatus());
            e.Handled = true;
        }
        else if (e.Key == Key.F2 && Keyboard.FocusedElement is not TextBox)
        {
            EditSelectedText();
            e.Handled = true;
        }
        else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.S)
        {
            Save_Click(this, new RoutedEventArgs());
            e.Handled = true;
        }
        else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.Z && Keyboard.FocusedElement is not TextBox)
        {
            Undo();
            e.Handled = true;
        }
        else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.C && Keyboard.FocusedElement is not TextBox)
        {
            CopySelection();
            e.Handled = true;
        }
        else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.V && Keyboard.FocusedElement is not TextBox)
        {
            PasteClipboard();
            e.Handled = true;
        }
    }

    private void BoardScroll_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (Keyboard.Modifiers != ModifierKeys.Control)
        {
            return;
        }

        var mouse = e.GetPosition(BoardScroll);
        var oldZoom = _zoom;
        var newZoom = Math.Clamp(_zoom + (e.Delta > 0 ? 0.1 : -0.1), 0.35, 2.4);
        if (Math.Abs(newZoom - oldZoom) < 0.001)
        {
            e.Handled = true;
            return;
        }

        var contentX = (BoardScroll.HorizontalOffset + mouse.X) / oldZoom;
        var contentY = (BoardScroll.VerticalOffset + mouse.Y) / oldZoom;

        _zoom = newZoom;
        Board.LayoutTransform = new ScaleTransform(_zoom, _zoom);
        BoardScroll.UpdateLayout();
        BoardScroll.ScrollToHorizontalOffset(contentX * _zoom - mouse.X);
        BoardScroll.ScrollToVerticalOffset(contentY * _zoom - mouse.Y);
        e.Handled = true;
        SetStatus($"Zoom {Math.Round(_zoom * 100)}%");
    }

    private void BoardScroll_PreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Middle)
        {
            return;
        }

        _panning = true;
        _panStart = e.GetPosition(BoardScroll);
        _panH = BoardScroll.HorizontalOffset;
        _panV = BoardScroll.VerticalOffset;
        BoardScroll.CaptureMouse();
        e.Handled = true;
    }

    private void BoardScroll_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (!_panning)
        {
            return;
        }

        var pos = e.GetPosition(BoardScroll);
        BoardScroll.ScrollToHorizontalOffset(_panH - (pos.X - _panStart.X));
        BoardScroll.ScrollToVerticalOffset(_panV - (pos.Y - _panStart.Y));
    }

    private void BoardScroll_PreviewMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (!_panning)
        {
            return;
        }

        _panning = false;
        BoardScroll.ReleaseMouseCapture();
    }

    private void ApplyCanvasSize()
    {
        Board.Width = _canvasWidth;
        Board.Height = _canvasHeight;
        EdgeLayer.Width = _canvasWidth;
        EdgeLayer.Height = _canvasHeight;
        NodeLayer.Width = _canvasWidth;
        NodeLayer.Height = _canvasHeight;
        SelectionLayer.Width = _canvasWidth;
        SelectionLayer.Height = _canvasHeight;
    }

    private void NormalizeCanvas()
    {
        if (_document.Nodes.Count == 0)
        {
            _canvasWidth = 4800;
            _canvasHeight = 3600;
            ApplyCanvasSize();
            return;
        }

        var minX = _document.Nodes.Min(n => n.X);
        var minY = _document.Nodes.Min(n => n.Y);
        var shiftX = minX < CanvasMargin ? CanvasMargin - minX + CanvasGrow : 0;
        var shiftY = minY < CanvasMargin ? CanvasMargin - minY + CanvasGrow : 0;
        if (shiftX != 0 || shiftY != 0)
        {
            foreach (var node in _document.Nodes)
            {
                node.X += shiftX;
                node.Y += shiftY;
            }
        }

        var maxX = _document.Nodes.Max(n => n.X + n.Width);
        var maxY = _document.Nodes.Max(n => n.Y + n.Height);
        _canvasWidth = Math.Max(4800, maxX + CanvasMargin + CanvasGrow);
        _canvasHeight = Math.Max(3600, maxY + CanvasMargin + CanvasGrow);
        ApplyCanvasSize();
    }

    private Point GrowCanvasForSelection(bool redraw = true)
    {
        if (_selectedNodeIds.Count == 0)
        {
            return new Point(0, 0);
        }

        var nodes = _document.Nodes.Where(n => _selectedNodeIds.Contains(n.Id)).ToList();
        return GrowCanvasForBounds(
            nodes.Min(n => n.X),
            nodes.Min(n => n.Y),
            nodes.Max(n => n.X + n.Width),
            nodes.Max(n => n.Y + n.Height),
            redraw);
    }

    private void GrowCanvasForNode(FlowNode node)
    {
        GrowCanvasForBounds(node.X, node.Y, node.X + node.Width, node.Y + node.Height);
    }

    private Point GrowCanvasForBounds(double minX, double minY, double maxX, double maxY, bool redraw = true)
    {
        var shiftX = 0.0;
        var shiftY = 0.0;

        if (minX < CanvasMargin)
        {
            shiftX = CanvasMargin - minX + CanvasGrow;
        }

        if (minY < CanvasMargin)
        {
            shiftY = CanvasMargin - minY + CanvasGrow;
        }

        if (shiftX != 0 || shiftY != 0)
        {
            foreach (var node in _document.Nodes)
            {
                node.X += shiftX;
                node.Y += shiftY;
            }

            _canvasWidth += shiftX;
            _canvasHeight += shiftY;
            ApplyCanvasSize();
            BoardScroll.ScrollToHorizontalOffset(BoardScroll.HorizontalOffset + shiftX * _zoom);
            BoardScroll.ScrollToVerticalOffset(BoardScroll.VerticalOffset + shiftY * _zoom);
            if (redraw)
            {
                Redraw();
            }
        }

        var grew = false;
        if (maxX + shiftX > _canvasWidth - CanvasMargin)
        {
            _canvasWidth = maxX + shiftX + CanvasMargin + CanvasGrow;
            grew = true;
        }

        if (maxY + shiftY > _canvasHeight - CanvasMargin)
        {
            _canvasHeight = maxY + shiftY + CanvasMargin + CanvasGrow;
            grew = true;
        }

        if (grew)
        {
            ApplyCanvasSize();
        }

        return new Point(shiftX, shiftY);
    }

    private void AddFolder_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Content: "Folder" } && ConsumeShapeDragClick())
        {
            return;
        }

        AddFolder(GetViewportCenter());
    }

    private void CloseFolder_Click(object sender, RoutedEventArgs e) => CloseFolder();

    private void Board_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is not Canvas)
        {
            return;
        }

        ShowCanvasContextMenu(GetCanvasPoint(e));
        e.Handled = true;
    }

    private void AddFolder(Point canvasPoint)
    {
        var folder = new FlowNode
        {
            Kind = NodeKind.Folder,
            Shape = NodeShape.RoundedRect,
            Text = "New folder",
            ParentFolderId = _document.OpenFolderId,
            X = Math.Max(10, canvasPoint.X - 80),
            Y = Math.Max(10, canvasPoint.Y - 36)
        };
        PushUndo();
        FitNode(folder);
        _document.Nodes.Add(folder);
        GrowCanvasForNode(folder);
        SelectOnly(folder.Id);
        SetStatus("Folder added. Drag bubbles onto it, then double-click the folder to open it.");
    }

    private void OpenFolder(string folderId)
    {
        var folder = FindNode(folderId);
        if (folder?.IsFolder != true)
        {
            return;
        }

        _document.OpenFolderId = folderId;
        _selectedNodeIds.Clear();
        _selectedEdgeId = null;
        Redraw();
        Dispatcher.BeginInvoke(FitToContent, System.Windows.Threading.DispatcherPriority.Loaded);
        SetStatus($"Opened \"{folder.Text}\". Other bubbles are hidden until you go Back.");
    }

    private void CloseFolder()
    {
        var current = FindNode(_document.OpenFolderId);
        _document.OpenFolderId = current?.ParentFolderId;
        _selectedNodeIds.Clear();
        Redraw();
        Dispatcher.BeginInvoke(FitToContent, System.Windows.Threading.DispatcherPriority.Loaded);
        SetStatus(_document.OpenFolderId is null ? "Back to the main scene." : "Moved up one folder.");
    }

    private void TryDropSelectionIntoFolder(Point canvasPoint)
    {
        var target = HitTestNode(canvasPoint);
        if (target?.IsFolder != true || _selectedNodeIds.Contains(target.Id))
        {
            return;
        }

        MoveNodesIntoFolder(_selectedNodeIds.ToList(), target.Id, recordUndo: false);
    }

    private void MoveNodesIntoFolder(IEnumerable<string> nodeIds, string folderId, bool recordUndo = true)
    {
        var folder = FindNode(folderId);
        if (folder?.IsFolder != true)
        {
            return;
        }

        var moved = 0;
        var moving = nodeIds.Distinct()
            .Select(FindNode)
            .Where(node => node is not null && node.Id != folderId && !IsAncestorFolder(folderId, node.Id) && node.ParentFolderId != folderId)
            .Cast<FlowNode>()
            .ToList();
        if (recordUndo && moving.Count > 0)
        {
            PushUndo();
        }

        foreach (var node in moving)
        {
            node.ParentFolderId = folderId;
            moved++;
        }

        if (moved > 0)
        {
            _selectedNodeIds.Clear();
            Redraw();
            SetStatus($"Moved {moved} item{(moved == 1 ? "" : "s")} into \"{folder.Text}\".");
        }
    }

    private bool IsAncestorFolder(string folderId, string possibleAncestorId)
    {
        var current = FindNode(folderId);
        while (current is not null)
        {
            if (current.Id == possibleAncestorId)
            {
                return true;
            }

            current = FindNode(current.ParentFolderId);
        }

        return false;
    }

    private void RemoveSelectedFromFolder()
    {
        var parentId = FindNode(_document.OpenFolderId)?.ParentFolderId;
        var moved = 0;
        var moving = _selectedNodeIds.Select(FindNode).Where(node => node is not null && node.ParentFolderId != parentId).Cast<FlowNode>().ToList();
        if (moving.Count > 0)
        {
            PushUndo();
        }

        foreach (var node in moving)
        {
            node.ParentFolderId = parentId;
            moved++;
        }

        if (moved > 0)
        {
            _selectedNodeIds.Clear();
            Redraw();
            SetStatus($"Moved {moved} item{(moved == 1 ? "" : "s")} out of the folder.");
        }
    }

    private void ShowCanvasContextMenu(Point canvasPoint)
    {
        var menu = CreateDarkMenu();
        menu.Items.Add(CreateMenuItem("Add bubble", () => AddNode(NodeShape.Bubble, canvasPoint)));
        menu.Items.Add(CreateMenuItem("Add folder", () => AddFolder(canvasPoint)));
        if (_document.OpenFolderId is not null)
        {
            menu.Items.Add(CreateMenuItem("Back", CloseFolder));
        }

        OpenMenu(menu);
    }

    private void ShowNodeContextMenu(FlowNode? node, Point _)
    {
        if (node is null)
        {
            return;
        }

        var menu = CreateDarkMenu();
        if (node.IsFolder)
        {
            menu.Items.Add(CreateMenuItem("Open folder", () => OpenFolder(node.Id)));
        }

        menu.Items.Add(CreateMenuItem("Edit text", EditSelectedText));
        menu.Items.Add(CreateMenuItem("Connect", () =>
        {
            _connectMode = true;
            _connectFromId = node.Id;
            ConnectButton.Content = "Connecting...";
            SetStatus("Click the bubble you want to connect to.");
        }));

        var addShape = new MenuItem { Header = "Add connected shape" };
        foreach (var shape in Enum.GetValues<NodeShape>())
        {
            var captured = shape;
            addShape.Items.Add(CreateMenuItem(ShapeLabel(captured), () => AddConnectedShape(node.Id, captured, new Point(node.X + node.Width + 90, node.Y + node.Height / 2))));
        }
        menu.Items.Add(addShape);

        var folders = VisibleNodes().Where(n => n.IsFolder && n.Id != node.Id).ToList();
        if (folders.Count > 0)
        {
            var move = new MenuItem { Header = "Move to folder" };
            foreach (var folder in folders)
            {
                var folderId = folder.Id;
                move.Items.Add(CreateMenuItem(folder.Text, () => MoveNodesIntoFolder(_selectedNodeIds.Count > 0 ? _selectedNodeIds : [node.Id], folderId)));
            }
            menu.Items.Add(move);
        }

        if (_document.OpenFolderId is not null)
        {
            menu.Items.Add(CreateMenuItem("Move out of folder", RemoveSelectedFromFolder));
        }

        menu.Items.Add(CreateMenuItem("Delete", DeleteSelection));
        OpenMenu(menu);
    }

    private void ShowAddShapeMenu(string fromId, Point dropPoint)
    {
        var panel = new StackPanel { Margin = new Thickness(8) };
        panel.Children.Add(new TextBlock
        {
            Text = "Add connected shape",
            Foreground = new SolidColorBrush(Color.FromRgb(240, 161, 90)),
            FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(4, 2, 4, 8)
        });

        var popup = new System.Windows.Controls.Primitives.Popup
        {
            Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint,
            StaysOpen = false,
            AllowsTransparency = true
        };

        void AddChoice(string label, Action action)
        {
            var button = new Button
            {
                Content = label,
                Margin = new Thickness(0, 0, 0, 6),
                Padding = new Thickness(10, 6, 10, 6),
                Background = new SolidColorBrush(Color.FromRgb(42, 42, 42)),
                Foreground = Brushes.White,
                BorderBrush = new SolidColorBrush(Color.FromRgb(70, 70, 70)),
                Cursor = Cursors.Hand
            };
            button.Click += (_, _) =>
            {
                popup.IsOpen = false;
                action();
            };
            panel.Children.Add(button);
        }

        foreach (var shape in Enum.GetValues<NodeShape>())
        {
            var captured = shape;
            AddChoice(ShapeLabel(captured), () => AddConnectedShape(fromId, captured, dropPoint));
        }

        AddChoice("Folder", () =>
        {
            PushUndo();
            _undoSuspend++;
            try
            {
                AddFolder(dropPoint);
                if (_selectedNodeIds.Count == 1)
                {
                    AddEdge(fromId, _selectedNodeIds.First());
                    Redraw();
                }
            }
            finally
            {
                _undoSuspend--;
            }
        });

        popup.Child = new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(32, 32, 32)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(70, 70, 70)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Child = panel,
            MinWidth = 160
        };
        popup.PlacementTarget = Board;
        popup.HorizontalOffset = dropPoint.X;
        popup.VerticalOffset = dropPoint.Y;
        popup.Placement = System.Windows.Controls.Primitives.PlacementMode.Relative;
        popup.IsOpen = true;
        SetStatus("Choose a shape to add and connect.");
    }

    private void AddConnectedShape(string fromId, NodeShape shape, Point dropPoint)
    {
        PushUndo();
        _undoSuspend++;
        try
        {
            AddNode(shape, dropPoint);
            if (_selectedNodeIds.Count == 1)
            {
                AddEdge(fromId, _selectedNodeIds.First());
                Redraw();
                SetStatus($"Added a connected {ShapeLabel(shape).ToLowerInvariant()}.");
            }
        }
        finally
        {
            _undoSuspend--;
        }
    }

    private static string ShapeLabel(NodeShape shape) => shape switch
    {
        NodeShape.RoundedRect => "Rounded box",
        _ => shape.ToString()
    };

    private ContextMenu CreateDarkMenu()
    {
        return new ContextMenu
        {
            Background = new SolidColorBrush(Color.FromRgb(32, 32, 32)),
            Foreground = Brushes.White,
            BorderBrush = new SolidColorBrush(Color.FromRgb(70, 70, 70)),
            Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint
        };
    }

    private static MenuItem CreateMenuItem(string header, Action action)
    {
        var item = new MenuItem
        {
            Header = header,
            Foreground = Brushes.White,
            Background = new SolidColorBrush(Color.FromRgb(32, 32, 32)),
            Padding = new Thickness(10, 6, 10, 6)
        };
        item.Click += (_, _) => action();
        return item;
    }

    private void OpenMenu(ContextMenu menu)
    {
        menu.PlacementTarget = this;
        menu.IsOpen = true;
    }

    private void BuildColorPalette()
    {
        ColorPalette.Children.Clear();
        foreach (var hex in PaletteColors)
        {
            ColorPalette.Children.Add(CreateColorCircle(hex, checkered: false));
        }

        if (!PaletteColors.Contains(_customColor, StringComparer.OrdinalIgnoreCase))
        {
            ColorPalette.Children.Add(CreateColorCircle(_customColor, checkered: false));
        }

        ColorPalette.Children.Add(CreateColorCircle(_customColor, checkered: true));
    }

    private Border CreateColorCircle(string hex, bool checkered)
    {
        var circle = new Border
        {
            Width = 22,
            Height = 22,
            CornerRadius = new CornerRadius(11),
            Margin = new Thickness(4),
            BorderBrush = new SolidColorBrush(Color.FromRgb(230, 230, 230)),
            BorderThickness = new Thickness(1),
            Background = checkered ? CreateCheckerBrush() : new SolidColorBrush(ParseHex(hex, Colors.Orange)),
            Cursor = Cursors.Hand,
            ToolTip = checkered ? "More colors" : hex,
            Tag = checkered ? "custom" : hex
        };

        circle.PreviewMouseLeftButtonDown += (_, e) =>
        {
            if (checkered)
            {
                var picked = PickCustomColor();
                if (picked is not null)
                {
                    _customColor = picked;
                    BuildColorPalette();
                    if (_selectedNodeIds.Count > 0)
                    {
                        ApplyColorToNodes(_document.Nodes.Where(n => _selectedNodeIds.Contains(n.Id)), picked);
                    }
                    else
                    {
                        SetStatus("Custom color ready. Drag a color circle onto a bubble, or select a bubble first.");
                    }
                }

                e.Handled = true;
                return;
            }

            _draggingColor = hex;
            _colorDragMoved = false;
            _shapeDragStart = e.GetPosition(this);
            circle.CaptureMouse();
            e.Handled = true;
        };

        return circle;
    }

    private static Brush CreateCheckerBrush()
    {
        var group = new DrawingGroup();
        group.Children.Add(new GeometryDrawing(Brushes.White, null, new RectangleGeometry(new Rect(0, 0, 6, 6))));
        group.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromRgb(90, 90, 90)), null, new RectangleGeometry(new Rect(6, 0, 6, 6))));
        group.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromRgb(90, 90, 90)), null, new RectangleGeometry(new Rect(0, 6, 6, 6))));
        group.Children.Add(new GeometryDrawing(Brushes.White, null, new RectangleGeometry(new Rect(6, 6, 6, 6))));
        return new DrawingBrush(group)
        {
            TileMode = TileMode.Tile,
            Viewport = new Rect(0, 0, 12, 12),
            ViewportUnits = BrushMappingMode.Absolute,
            Stretch = Stretch.None
        };
    }

    private void ShowColorGhost(string hex)
    {
        HideColorGhost();
        _colorGhost = new Border
        {
            Width = 22,
            Height = 22,
            CornerRadius = new CornerRadius(11),
            Background = new SolidColorBrush(ParseHex(hex, Colors.Orange)),
            BorderBrush = Brushes.White,
            BorderThickness = new Thickness(1),
            IsHitTestVisible = false,
            Opacity = 0.95
        };
        NodeLayer.Children.Add(_colorGhost);
    }

    private void HideColorGhost()
    {
        if (_colorGhost is not null)
        {
            NodeLayer.Children.Remove(_colorGhost);
            _colorGhost = null;
        }
    }

    private void FinishColorDrag()
    {
        Mouse.Capture(null);
        HideColorGhost();
        _draggingColor = null;
        _colorDragMoved = false;
    }

    private void ApplyColorToNodes(IEnumerable<FlowNode> nodes, string hex)
    {
        var targets = nodes.Where(n => !string.Equals(n.FillColor ?? DefaultFillHex(n), hex, StringComparison.OrdinalIgnoreCase)).ToList();
        if (targets.Count == 0)
        {
            SetStatus("Those bubbles already use that color.");
            return;
        }

        PushUndo();
        foreach (var node in targets)
        {
            node.FillColor = hex;
        }

        Redraw();
        SetStatus(targets.Count == 1
            ? $"Changed \"{targets[0].Text}\" color."
            : $"Changed color on {targets.Count} bubbles.");
    }

    private string? PickCustomColor()
    {
        var dialog = new Window
        {
            Title = "More colors",
            Width = 360,
            Height = 430,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = this,
            Background = new SolidColorBrush(Color.FromRgb(27, 27, 27)),
            Foreground = Brushes.White,
            ResizeMode = ResizeMode.NoResize
        };

        var selected = ParseHex(_customColor, Color.FromRgb(79, 195, 247));
        var preview = new Border
        {
            Height = 36,
            CornerRadius = new CornerRadius(6),
            Margin = new Thickness(16, 16, 16, 8),
            Background = new SolidColorBrush(selected),
            BorderBrush = new SolidColorBrush(Color.FromRgb(80, 80, 80)),
            BorderThickness = new Thickness(1)
        };
        var hexBox = new TextBox
        {
            Text = ToHex(selected),
            Margin = new Thickness(16, 0, 16, 8),
            Padding = new Thickness(8, 6, 8, 6),
            Background = new SolidColorBrush(Color.FromRgb(36, 36, 36)),
            Foreground = Brushes.White,
            CaretBrush = Brushes.White,
            BorderBrush = new SolidColorBrush(Color.FromRgb(70, 70, 70))
        };

        Slider MakeSlider(byte value) => new()
        {
            Minimum = 0,
            Maximum = 255,
            Value = value,
            Margin = new Thickness(16, 0, 16, 6)
        };

        var red = MakeSlider(selected.R);
        var green = MakeSlider(selected.G);
        var blue = MakeSlider(selected.B);
        var updating = false;

        void SyncFromSliders()
        {
            if (updating)
            {
                return;
            }

            updating = true;
            selected = Color.FromRgb((byte)red.Value, (byte)green.Value, (byte)blue.Value);
            preview.Background = new SolidColorBrush(selected);
            hexBox.Text = ToHex(selected);
            updating = false;
        }

        red.ValueChanged += (_, _) => SyncFromSliders();
        green.ValueChanged += (_, _) => SyncFromSliders();
        blue.ValueChanged += (_, _) => SyncFromSliders();
        hexBox.TextChanged += (_, _) =>
        {
            if (updating)
            {
                return;
            }

            try
            {
                selected = ParseHex(hexBox.Text, selected);
                updating = true;
                red.Value = selected.R;
                green.Value = selected.G;
                blue.Value = selected.B;
                preview.Background = new SolidColorBrush(selected);
                updating = false;
            }
            catch
            {
                // Keep the last valid color while the hex value is incomplete.
            }
        };

        var extras = new WrapPanel { Margin = new Thickness(12, 4, 12, 8) };
        foreach (var hex in new[]
                 {
                     "#FF7043", "#FFCA28", "#9CCC65", "#26C6DA", "#42A5F5", "#7E57C2",
                     "#EC407A", "#8D6E63", "#B0BEC5", "#FFFFFF", "#000000", "#FF8A65",
                     "#AED581", "#4DD0E1", "#64B5F6", "#BA68C8", "#F06292", "#A1887F"
                 })
        {
            var swatch = hex;
            var chip = new Border
            {
                Width = 24,
                Height = 24,
                CornerRadius = new CornerRadius(12),
                Margin = new Thickness(4),
                Background = new SolidColorBrush(ParseHex(swatch, Colors.White)),
                BorderBrush = Brushes.White,
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand
            };
            chip.MouseLeftButtonDown += (_, _) =>
            {
                selected = ParseHex(swatch, selected);
                updating = true;
                red.Value = selected.R;
                green.Value = selected.G;
                blue.Value = selected.B;
                preview.Background = new SolidColorBrush(selected);
                hexBox.Text = ToHex(selected);
                updating = false;
            };
            extras.Children.Add(chip);
        }

        string? result = null;
        var ok = new Button { Content = "Use color", Width = 90, Margin = new Thickness(0, 0, 8, 0), IsDefault = true };
        var cancel = new Button { Content = "Cancel", Width = 80, IsCancel = true };
        ok.Click += (_, _) =>
        {
            result = ToHex(selected);
            dialog.DialogResult = true;
        };

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(16, 8, 16, 16)
        };
        buttons.Children.Add(ok);
        buttons.Children.Add(cancel);

        var layout = new DockPanel();
        DockPanel.SetDock(buttons, Dock.Bottom);
        DockPanel.SetDock(preview, Dock.Top);
        layout.Children.Add(buttons);
        layout.Children.Add(preview);
        var body = new StackPanel();
        body.Children.Add(new TextBlock { Text = "More colors", Margin = new Thickness(16, 0, 16, 8), Foreground = new SolidColorBrush(Color.FromRgb(240, 161, 90)), FontWeight = FontWeights.SemiBold });
        body.Children.Add(extras);
        body.Children.Add(new TextBlock { Text = "Red", Margin = new Thickness(16, 4, 16, 0), Foreground = Brushes.White });
        body.Children.Add(red);
        body.Children.Add(new TextBlock { Text = "Green", Margin = new Thickness(16, 4, 16, 0), Foreground = Brushes.White });
        body.Children.Add(green);
        body.Children.Add(new TextBlock { Text = "Blue", Margin = new Thickness(16, 4, 16, 0), Foreground = Brushes.White });
        body.Children.Add(blue);
        body.Children.Add(hexBox);
        layout.Children.Add(body);
        dialog.Content = layout;
        return dialog.ShowDialog() == true ? result : null;
    }

    private string SerializeDocument() => JsonSerializer.Serialize(_document, _jsonOptions);

    private void PushUndo()
    {
        if (_undoRestoring || _undoSuspend > 0)
        {
            return;
        }

        PushUndoState(SerializeDocument());
    }

    private void PushUndoState(string snapshot)
    {
        if (_undoRestoring)
        {
            return;
        }

        _undoStack.Push(snapshot);
        while (_undoStack.Count > 60)
        {
            var items = _undoStack.Reverse().Take(60).Reverse().ToList();
            _undoStack.Clear();
            foreach (var item in items)
            {
                _undoStack.Push(item);
            }
        }
    }

    private void CommitTextUndo()
    {
        if (_pendingTextUndo is null)
        {
            return;
        }

        if (!string.Equals(SerializeDocument(), _pendingTextUndo, StringComparison.Ordinal))
        {
            PushUndoState(_pendingTextUndo);
        }

        _pendingTextUndo = null;
    }

    private void CommitMoveUndo()
    {
        if (_moveUndoSnapshot is null)
        {
            return;
        }

        var moved = _selectedNodeIds.Any(id =>
        {
            var node = FindNode(id);
            if (node is null || !_dragStartPositions.TryGetValue(id, out var start))
            {
                return _moveStartParents is not null && _moveStartParents.TryGetValue(id, out var parent) && node?.ParentFolderId != parent;
            }

            var parentChanged = _moveStartParents is not null &&
                                _moveStartParents.TryGetValue(id, out var startParent) &&
                                node.ParentFolderId != startParent;
            return parentChanged || Math.Abs(node.X - start.X) > 0.5 || Math.Abs(node.Y - start.Y) > 0.5;
        });

        if (!moved && !string.Equals(SerializeDocument(), _moveUndoSnapshot, StringComparison.Ordinal))
        {
            moved = true;
        }

        if (moved)
        {
            PushUndoState(_moveUndoSnapshot);
        }
    }

    private void Undo()
    {
        CommitTextUndo();
        if (_undoStack.Count == 0)
        {
            SetStatus("Nothing to undo.");
            return;
        }

        var snapshot = _undoStack.Pop();
        var document = JsonSerializer.Deserialize<FlowchartDocument>(snapshot, _jsonOptions);
        if (document is null)
        {
            return;
        }

        _undoRestoring = true;
        LoadDocument(document);
        _undoRestoring = false;
        SetStatus("Undid the last change.");
    }

    private void CopySelection()
    {
        if (_selectedNodeIds.Count == 0)
        {
            SetStatus("Select bubbles to copy.");
            return;
        }

        var ids = ExpandSelectionWithFolderChildren(_selectedNodeIds);
        var nodes = _document.Nodes.Where(n => ids.Contains(n.Id)).Select(CloneNode).ToList();
        var edges = _document.Edges.Where(e => ids.Contains(e.FromId) && ids.Contains(e.ToId)).Select(CloneEdge).ToList();
        _clipboard = new FlowchartDocument
        {
            Title = "Clipboard",
            Nodes = nodes,
            Edges = edges
        };
        SetStatus(ids.Count == 1 ? "Copied 1 item." : $"Copied {ids.Count} items.");
    }

    private void PasteClipboard()
    {
        if (_clipboard is null || _clipboard.Nodes.Count == 0)
        {
            SetStatus("Nothing to paste.");
            return;
        }

        PushUndo();
        var idMap = _clipboard.Nodes.ToDictionary(n => n.Id, _ => Guid.NewGuid().ToString("N"));
        var pastedIds = new List<string>();
        foreach (var source in _clipboard.Nodes)
        {
            var clone = CloneNode(source);
            clone.Id = idMap[source.Id];
            clone.X += 36;
            clone.Y += 36;
            clone.ParentFolderId = source.ParentFolderId is not null && idMap.ContainsKey(source.ParentFolderId)
                ? idMap[source.ParentFolderId]
                : _document.OpenFolderId;
            FitNode(clone);
            _document.Nodes.Add(clone);
            GrowCanvasForNode(clone);
            pastedIds.Add(clone.Id);
        }

        foreach (var edge in _clipboard.Edges)
        {
            if (idMap.TryGetValue(edge.FromId, out var fromId) && idMap.TryGetValue(edge.ToId, out var toId))
            {
                _document.Edges.Add(new FlowEdge { FromId = fromId, ToId = toId });
            }
        }

        foreach (var source in _clipboard.Nodes)
        {
            source.X += 36;
            source.Y += 36;
        }

        SetSelection(pastedIds);
        Redraw();
        SetStatus(pastedIds.Count == 1 ? "Pasted 1 item." : $"Pasted {pastedIds.Count} items.");
    }

    private HashSet<string> ExpandSelectionWithFolderChildren(IEnumerable<string> selectedIds)
    {
        var ids = selectedIds.ToHashSet();
        var added = true;
        while (added)
        {
            added = false;
            foreach (var node in _document.Nodes)
            {
                if (node.ParentFolderId is not null && ids.Contains(node.ParentFolderId) && ids.Add(node.Id))
                {
                    added = true;
                }
            }
        }

        return ids;
    }

    private static FlowNode CloneNode(FlowNode node) => new()
    {
        Id = node.Id,
        Text = node.Text,
        Kind = node.Kind,
        Shape = node.Shape,
        X = node.X,
        Y = node.Y,
        Width = node.Width,
        Height = node.Height,
        HeroIds = [.. node.HeroIds],
        ParentFolderId = node.ParentFolderId,
        FillColor = node.FillColor
    };

    private static FlowEdge CloneEdge(FlowEdge edge) => new()
    {
        Id = Guid.NewGuid().ToString("N"),
        FromId = edge.FromId,
        ToId = edge.ToId
    };

    private static Color NodeFillColor(FlowNode node) =>
        ParseHex(node.FillColor, ParseHex(DefaultFillHex(node), Color.FromRgb(181, 96, 28)));

    private static string DefaultFillHex(FlowNode node) => node.IsFolder ? DefaultFolderFill : DefaultShapeFill;

    private static Color ParseHex(string? hex, Color fallback)
    {
        if (string.IsNullOrWhiteSpace(hex))
        {
            return fallback;
        }

        try
        {
            var value = hex.Trim();
            if (!value.StartsWith('#'))
            {
                value = "#" + value;
            }

            return (Color)ColorConverter.ConvertFromString(value)!;
        }
        catch
        {
            return fallback;
        }
    }

    private static string ToHex(Color color) => $"#{color.R:X2}{color.G:X2}{color.B:X2}";

    private static Color Darken(Color color) =>
        Color.FromRgb((byte)(color.R * 0.45), (byte)(color.G * 0.45), (byte)(color.B * 0.45));

    private static Brush ContrastBrush(Color color)
    {
        var luminance = (0.299 * color.R + 0.587 * color.G + 0.114 * color.B) / 255;
        return luminance > 0.62 ? Brushes.Black : Brushes.White;
    }
}
