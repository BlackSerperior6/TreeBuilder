using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;

namespace TreeBuilder;

/// <summary>Цвета классов (одинаковые на дереве, карте и в легенде).</summary>
public static class Palette
{
    private static readonly string[] Hex =
    {
        "#81c784", "#ffd54f", "#e57373", "#64b5f6", "#ba68c8",
        "#4db6ac", "#ff8a65", "#a1887f", "#90a4ae", "#dce775",
    };

    public static IBrush Class(int c) => new SolidColorBrush(Color.Parse(Hex[c % Hex.Length]));

    /// <summary>Легенда: цветной квадрат + название класса.</summary>
    public static Control Legend(DatasetModel ds)
    {
        var wrap = new WrapPanel { Margin = new Thickness(0, 4) };
        for (int c = 0; c < ds.Target.N; c++)
        {
            wrap.Children.Add(new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 6,
                Margin = new Thickness(0, 0, 18, 4),
                Children =
                {
                    new Border { Width = 18, Height = 14, Background = Class(c), BorderBrush = Brushes.Gray, BorderThickness = new Thickness(1) },
                    new TextBlock { Text = $"{ds.Target.Code} = {ds.Target.Values[c]}", VerticalAlignment = VerticalAlignment.Center },
                },
            });
        }
        return wrap;
    }
}

/// <summary>Рисует дерево решений на Canvas.</summary>
public static class TreeRenderer
{
    private const double LevelH = 100;   // расстояние между ярусами
    private const double Gap = 18;       // промежуток между соседними поддеревьями
    private const double Margin = 20;
    private const double CharW = 7.4;    // приблизительная ширина символа при FontSize 12

    public static Control Build(DatasetModel ds, TreeNode root)
    {
        string Title(TreeNode n) => n.IsLeaf
            ? $"{ds.Target.Code} = {ds.Target.Values[n.Leaf!.Value]}"
            : ds.Attrs[n.Attr].Name + " ?";
        string Sub(TreeNode n) => !n.IsLeaf ? ""
            : n.Empty ? "нет примеров"
            : "пр. " + string.Join(",", n.Idx.Select(i => i + 1)) + (n.Conflict ? " (!)" : "");
        double BoxW(TreeNode n) => Math.Max(70, Math.Max(Title(n).Length * CharW, Sub(n).Length * 6.0) + 22);
        double BoxH(TreeNode n) => n.IsLeaf ? 44 : 32;

        // 1) ширина поддерева = max(ширина своей рамки, сумма ширин детей)
        var width = new Dictionary<TreeNode, double>();
        double Measure(TreeNode n)
        {
            double own = BoxW(n) + Gap;
            if (n.IsLeaf) return width[n] = own;
            double sum = n.Children.Values.Sum(c => Measure(c));
            return width[n] = Math.Max(own, sum);
        }
        Measure(root);

        // 2) координаты: дети раскладываются слева направо, родитель — по центру над ними
        var pos = new Dictionary<TreeNode, Point>();  // верхний центр рамки
        int maxDepth = 0;
        void Place(TreeNode n, double left, int depth)
        {
            maxDepth = Math.Max(maxDepth, depth);
            double w = width[n];
            if (!n.IsLeaf)
            {
                double sum = n.Children.Values.Sum(c => width[c]);
                double x = left + (w - sum) / 2;
                foreach (var c in n.Children.Values)
                {
                    Place(c, x, depth + 1);
                    x += width[c];
                }
            }
            pos[n] = new Point(left + w / 2, Margin + depth * LevelH);
        }
        Place(root, Margin, 0);

        var canvas = new Canvas
        {
            Width = width[root] + 2 * Margin,
            Height = Margin * 2 + maxDepth * LevelH + 50,
            Background = Brushes.White,
        };

        // 3) рёбра с подписями значений признака
        foreach (var (node, p) in pos)
        {
            if (node.IsLeaf) continue;
            var attr = ds.Attrs[node.Attr];
            foreach (var (v, ch) in node.Children)
            {
                var c = pos[ch];
                var from = new Point(p.X, p.Y + BoxH(node));
                canvas.Children.Add(new Line { StartPoint = from, EndPoint = c, Stroke = Brushes.DimGray, StrokeThickness = 1.4 });

                string label = attr.Values[v];
                double lw = label.Length * 6.6 + 10;
                var tag = new Border
                {
                    Background = Brushes.White,
                    BorderBrush = Brushes.LightGray,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(3),
                    Padding = new Thickness(3, 0),
                    Child = new TextBlock { Text = label, FontSize = 11, Foreground = Brushes.DarkBlue },
                };
                Canvas.SetLeft(tag, (from.X + c.X) / 2 - lw / 2);
                Canvas.SetTop(tag, (from.Y + c.Y) / 2 - 9);
                canvas.Children.Add(tag);
            }
        }

        // 4) рамки узлов: вопросы — серые, листья — цвет класса
        foreach (var (node, p) in pos)
        {
            double bw = BoxW(node), bh = BoxH(node);
            var content = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            content.Children.Add(new TextBlock
            {
                Text = Title(node),
                FontSize = 12,
                FontWeight = FontWeight.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Center,
            });
            if (node.IsLeaf)
                content.Children.Add(new TextBlock
                {
                    Text = Sub(node),
                    FontSize = 10,
                    Foreground = Brushes.DimGray,
                    HorizontalAlignment = HorizontalAlignment.Center,
                });

            var box = new Border
            {
                Width = bw,
                Height = bh,
                Background = node.IsLeaf ? Palette.Class(node.Leaf!.Value) : new SolidColorBrush(Color.Parse("#eceff1")),
                BorderBrush = Brushes.Black,
                BorderThickness = new Thickness(node.IsLeaf ? 1 : 1.5),
                CornerRadius = new CornerRadius(node.IsLeaf ? 4 : 14),
                Child = content,
            };
            Canvas.SetLeft(box, p.X - bw / 2);
            Canvas.SetTop(box, p.Y);
            canvas.Children.Add(box);
        }

        var panel = new StackPanel { Spacing = 6, Margin = new Thickness(10) };
        panel.Children.Add(new TextBlock
        {
            Text = "Дерево решений ID3. Овалы — вопросы (признаки), прямоугольники — листья-ответы; " +
                   "«пр.» — номера примеров таблицы, попавших в лист.",
            TextWrapping = TextWrapping.Wrap,
        });
        panel.Children.Add(Palette.Legend(ds));
        panel.Children.Add(canvas);
        return panel;
    }
}

/// <summary>
/// Геометрическая интерпретация: пространство признаков, развёрнутое на плоскость
/// (области классов и их границы-правила).
/// По горизонтали — декартово произведение одних признаков дерева, по вертикали — других;
/// каждая клетка закрашена ответом дерева. Признаки, которые дерево не использует,
/// на разбиение не влияют, поэтому на карту не выносятся.
/// </summary>
public static class GeometryRenderer
{
    private const long MaxCells = 6000;

    private static List<int[]> Cartesian(DatasetModel ds, List<int> attrs)
    {
        var res = new List<int[]> { Array.Empty<int>() };
        foreach (int a in attrs)
            res = res.SelectMany(p => Enumerable.Range(0, ds.Attrs[a].N).Select(v => p.Append(v).ToArray())).ToList();
        return res;
    }

    public static Control Build(DatasetModel ds, TreeNode root)
    {
        var panel = new StackPanel { Spacing = 8, Margin = new Thickness(10) };
        var used = Id3.UsedAttrs(root);
        var (leaves, _, _) = Id3.Stats(root);
        var unused = Enumerable.Range(0, ds.Attrs.Count).Where(a => !used.Contains(a)).ToList();

        if (used.Count == 0)
        {
            panel.Children.Add(new TextBlock { Text = "Дерево состоит из одного листа: все примеры одного класса. Пространство не разбивается." });
            return panel;
        }

        var xa = used.Where((_, i) => i % 2 == 0).ToList();   // признаки по горизонтали
        var ya = used.Where((_, i) => i % 2 == 1).ToList();   // признаки по вертикали
        var xc = Cartesian(ds, xa);
        var yc = Cartesian(ds, ya);

        panel.Children.Add(new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            Text =
                $"Полное пространство признаков: {string.Join(" × ", ds.Attrs.Select(a => a.N))} = {ds.SpaceSize()} клеток.\n" +
                $"Дерево разрезает его плоскостями, перпендикулярными осям признаков, на {leaves} областей (по числу листьев).\n" +
                $"По горизонтали: {string.Join(" × ", xa.Select(a => ds.Attrs[a].Name))};  " +
                $"по вертикали: {(ya.Count == 0 ? "—" : string.Join(" × ", ya.Select(a => ds.Attrs[a].Name)))}.\n" +
                (unused.Count == 0 ? "" :
                    $"Не участвуют (области вдоль этих осей не делятся): {string.Join(", ", unused.Select(a => ds.Attrs[a].Name))}.\n") +
                "Жирные числа в клетке — номера примеров из таблицы.",
        });
        panel.Children.Add(Palette.Legend(ds));

        if ((long)xc.Count * yc.Count > MaxCells)
        {
            panel.Children.Add(new TextBlock { Text = $"Карта слишком большая ({xc.Count * (long)yc.Count} клеток) — не отображается.", Foreground = Brushes.Red });
            return panel;
        }

        string ColLabel(int[] c) => string.Join("\n", xa.Select((a, k) => $"{ds.Attrs[a].Code}={ds.Attrs[a].Values[c[k]]}"));
        string RowLabel(int[] c) => ya.Count == 0 ? "(все)" : string.Join("  ", ya.Select((a, k) => $"{ds.Attrs[a].Code}={ds.Attrs[a].Values[c[k]]}"));

        double cellW = Math.Max(84, xc.Max(c => ColLabel(c).Split('\n').Max(s => s.Length)) * 6.6 + 10);
        double cellH = 46;
        double headH = xa.Count * 15 + 10;
        double rowHeadW = Math.Max(70, yc.Max(c => RowLabel(c).Length) * 6.8 + 14);

        var canvas = new Canvas
        {
            Width = rowHeadW + xc.Count * cellW + 10,
            Height = headH + yc.Count * cellH + 10,
        };

        // Какие примеры таблицы попадают в какую клетку (по используемым признакам).
        var seen = new Dictionary<string, List<int>>();
        for (int i = 0; i < ds.Y.Count; i++)
        {
            string key = string.Join(",", used.Select(a => ds.X[i][a]));
            if (!seen.TryGetValue(key, out var list)) seen[key] = list = new List<int>();
            list.Add(i + 1);
        }

        for (int j = 0; j < xc.Count; j++)
        {
            var head = new TextBlock { Text = ColLabel(xc[j]), FontSize = 10, Width = cellW, TextAlignment = TextAlignment.Center };
            Canvas.SetLeft(head, rowHeadW + j * cellW);
            Canvas.SetTop(head, 2);
            canvas.Children.Add(head);
        }

        for (int i = 0; i < yc.Count; i++)
        {
            var rh = new TextBlock { Text = RowLabel(yc[i]), FontSize = 10, Width = rowHeadW - 8, TextAlignment = TextAlignment.Right };
            Canvas.SetLeft(rh, 0);
            Canvas.SetTop(rh, headH + i * cellH + cellH / 2 - 7);
            canvas.Children.Add(rh);

            for (int j = 0; j < xc.Count; j++)
            {
                // Объект-представитель клетки: неиспользуемые признаки = 0 (на ответ не влияют).
                var x = new int[ds.Attrs.Count];
                for (int k = 0; k < xa.Count; k++) x[xa[k]] = xc[j][k];
                for (int k = 0; k < ya.Count; k++) x[ya[k]] = yc[i][k];
                int cls = Id3.Predict(root, x);

                string key = string.Join(",", used.Select(a => x[a]));
                var cellContent = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                cellContent.Children.Add(new TextBlock
                {
                    Text = ds.Target.Values[cls],
                    FontSize = 11,
                    TextAlignment = TextAlignment.Center,
                    TextWrapping = TextWrapping.Wrap,
                    HorizontalAlignment = HorizontalAlignment.Center,
                });
                if (seen.TryGetValue(key, out var ex))
                    cellContent.Children.Add(new TextBlock
                    {
                        Text = string.Join(",", ex),
                        FontSize = 10,
                        FontWeight = FontWeight.Bold,
                        HorizontalAlignment = HorizontalAlignment.Center,
                    });

                var cell = new Border
                {
                    Width = cellW - 2,
                    Height = cellH - 2,
                    Background = Palette.Class(cls),
                    BorderBrush = Brushes.White,
                    BorderThickness = new Thickness(1),
                    Child = cellContent,
                };
                Canvas.SetLeft(cell, rowHeadW + j * cellW);
                Canvas.SetTop(cell, headH + i * cellH);
                canvas.Children.Add(cell);
            }
        }

        panel.Children.Add(canvas);
        return panel;
    }
}
