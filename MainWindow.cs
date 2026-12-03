using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;

namespace TreeBuilder;

/// <summary>
/// Главное окно.
/// Слева — ввод датасета (как конструктор Dataset): атрибуты, целевой параметр, примеры.
/// Справа — результаты: расчёт ID3, дерево, логическая функция, геометрия, прогноз.
/// </summary>
public sealed class MainWindow : Window
{
    // ---- строки редактора атрибутов и таблицы примеров ----
    private sealed class AttrRow
    {
        public TextBox Code = null!, Name = null!, Values = null!;
        public Control Panel = null!;
    }

    private sealed class ExampleRow
    {
        public ComboBox Y = null!;
        public ComboBox[] A = null!;
        public Button Del = null!;
        public TextBlock Num = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };
    }

    private static readonly FontFamily Mono = new("Consolas, DejaVu Sans Mono, Liberation Mono, Courier New, monospace");

    private readonly ComboBox _template;
    private readonly TextBox _title;
    private readonly StackPanel _attrPanel = new() { Spacing = 4 };
    private readonly List<AttrRow> _attrRows = new();
    private readonly TextBox _tCode, _tName, _tValues;
    private readonly Grid _exGrid = new();
    private readonly List<ExampleRow> _examples = new();
    private readonly TextBlock _status;
    private readonly TabControl _tabs;
    private readonly TextBox _log, _formula;
    private readonly ContentControl _treeHost = new(), _geoHost = new(), _predHost = new();

    // Применённая структура (атрибуты и цель), под которую построены выпадающие списки примеров.
    private List<AttributeDef> _sAttrs = new();
    private AttributeDef _sTarget = new("Y", "Y", "0", "1");

    public MainWindow()
    {
        Title = "Дерево решений ID3";
        Width = 1450;
        Height = 900;

        // ================= верхняя панель =================
        _template = new ComboBox { ItemsSource = Templates.Names, SelectedIndex = 0, Width = 260 };
        var loadBtn = Btn("Загрузить шаблон", (_, _) => LoadTemplate(_template.SelectedIndex));
        var buildBtn = Btn("▶  Построить дерево", (_, _) => BuildTree());
        buildBtn.FontWeight = FontWeight.Bold;
        buildBtn.Background = new SolidColorBrush(Color.Parse("#c8e6c9"));

        var toolbar = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Margin = new Thickness(10, 8),
            Children = { Lbl("Шаблон:"), _template, loadBtn, new Border { Width = 30 }, buildBtn },
        };

        _status = new TextBlock { Margin = new Thickness(10, 4), TextWrapping = TextWrapping.Wrap };

        // ================= левая панель: ввод =================
        _title = new TextBox { Watermark = "Название датасета" };
        _tCode = new TextBox { Width = 70, Watermark = "Код" };
        _tName = new TextBox { Width = 170, Watermark = "Название" };
        _tValues = new TextBox { Width = 250, Watermark = "класс1, класс2, ..." };

        var attrHeader = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 4,
            Children =
            {
                new TextBlock { Text = "Код", Width = 70, Foreground = Brushes.Gray },
                new TextBlock { Text = "Название", Width = 170, Foreground = Brushes.Gray },
                new TextBlock { Text = "Значения через запятую (код 0, 1, 2, ...)", Width = 250, Foreground = Brushes.Gray },
            },
        };

        var exScroll = new ScrollViewer
        {
            Content = _exGrid,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
        };

        var input = new StackPanel
        {
            Spacing = 8,
            Margin = new Thickness(10),
            Children =
            {
                Section("Название датасета"),
                _title,

                Section("1. Атрибуты (признаки x1, x2, ...)"),
                attrHeader,
                _attrPanel,
                Btn("+ атрибут", (_, _) => AddAttrRow("x" + (_attrRows.Count + 1), "", "нет, да")),

                Section("2. Целевой параметр Y (решение эксперта)"),
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Children = { _tCode, _tName, _tValues } },

                Btn("Применить структуру к таблице примеров", (_, _) => SafeRun(() =>
                {
                    ApplyStructure();
                    SetStatus("Структура применена: столбцы таблицы примеров обновлены.", false);
                })),

                Section("3. Примеры (решения эксперта)"),
                Hint("Каждая строка — один случай: решение Y и значения признаков. " +
                     "После изменения атрибутов нажмите «Применить структуру» — уже введённые значения сохранятся."),
                exScroll,
                Btn("+ пример", (_, _) => SafeRun(() =>
                {
                    _examples.Add(MakeExampleRow(new int[_sAttrs.Count], 0));
                    LayoutExamples();
                })),
            },
        };

        var left = new ScrollViewer
        {
            Content = input,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        };

        // ================= правая панель: результаты =================
        _log = ReadOnlyText();
        _formula = ReadOnlyText();
        _tabs = new TabControl();
        _tabs.Items.Add(new TabItem { Header = "Расчёт ID3", Content = _log });
        _tabs.Items.Add(new TabItem { Header = "Дерево", Content = Scroll(_treeHost) });
        _tabs.Items.Add(new TabItem { Header = "Логическая функция", Content = _formula });
        _tabs.Items.Add(new TabItem { Header = "Геометрия", Content = Scroll(_geoHost) });
        _tabs.Items.Add(new TabItem { Header = "Прогноз", Content = Scroll(_predHost) });

        var center = new Grid { ColumnDefinitions = new ColumnDefinitions("640,5,*") };
        var splitter = new GridSplitter { ResizeDirection = GridResizeDirection.Columns, Background = Brushes.LightGray };
        Grid.SetColumn(left, 0);
        Grid.SetColumn(splitter, 1);
        Grid.SetColumn(_tabs, 2);
        center.Children.Add(left);
        center.Children.Add(splitter);
        center.Children.Add(_tabs);

        var root = new DockPanel();
        var top = new Border { Child = toolbar, Background = new SolidColorBrush(Color.Parse("#f5f5f5")) };
        DockPanel.SetDock(top, Dock.Top);
        DockPanel.SetDock(_status, Dock.Bottom);
        root.Children.Add(top);
        root.Children.Add(_status);
        root.Children.Add(center);
        Content = root;

        LoadTemplate(0);
    }

    // ===================================================================== шаблоны
    private void LoadTemplate(int index)
    {
        var m = Templates.Get(index);
        _title.Text = m.Title;

        _attrRows.Clear();
        _attrPanel.Children.Clear();
        foreach (var a in m.Attrs) AddAttrRow(a.Code, a.Name, string.Join(", ", a.Values));

        _tCode.Text = m.Target.Code;
        _tName.Text = m.Target.Name;
        _tValues.Text = string.Join(", ", m.Target.Values);

        _sAttrs = m.Attrs.ToList();
        _sTarget = m.Target;
        _examples.Clear();
        for (int i = 0; i < m.Y.Count; i++) _examples.Add(MakeExampleRow(m.X[i], m.Y[i]));
        LayoutExamples();

        ClearResults();
        SetStatus($"Загружен шаблон «{Templates.Names[Math.Clamp(index, 0, Templates.Names.Length - 1)]}»: " +
                  $"{m.Attrs.Count} признаков, {m.Target.N} классов, {m.Y.Count} примеров. Нажмите «Построить дерево».", false);
    }

    // ===================================================================== атрибуты
    private void AddAttrRow(string code, string name, string values)
    {
        var row = new AttrRow
        {
            Code = new TextBox { Width = 70, Text = code, Watermark = "Код" },
            Name = new TextBox { Width = 170, Text = name, Watermark = "Название" },
            Values = new TextBox { Width = 250, Text = values, Watermark = "значение1, значение2, ..." },
        };
        var del = new Button { Content = "✕" };
        ToolTip.SetTip(del, "Удалить атрибут");
        row.Panel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 4,
            Children = { row.Code, row.Name, row.Values, del },
        };
        del.Click += (_, _) =>
        {
            _attrRows.Remove(row);
            _attrPanel.Children.Remove(row.Panel);
        };
        _attrRows.Add(row);
        _attrPanel.Children.Add(row.Panel);
    }

    private static List<string> SplitValues(string? s) =>
        (s ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();

    /// <summary>Читает поля атрибутов и цели и проверяет их.</summary>
    private (List<AttributeDef> Attrs, AttributeDef Target) ParseStructure()
    {
        if (_attrRows.Count == 0) throw new InvalidOperationException("Добавьте хотя бы один атрибут.");
        var codes = new HashSet<string>();

        AttributeDef Parse(string? code, string? name, string? values, string what, int minValues)
        {
            code = (code ?? "").Trim();
            if (code.Length == 0) throw new InvalidOperationException($"{what}: не задан код.");
            if (!codes.Add(code)) throw new InvalidOperationException($"Код «{code}» повторяется.");
            var vals = SplitValues(values);
            if (vals.Count < minValues)
                throw new InvalidOperationException($"{what} «{code}»: нужно не меньше {minValues} значений через запятую.");
            if (vals.Distinct().Count() != vals.Count)
                throw new InvalidOperationException($"{what} «{code}»: значения повторяются.");
            return new AttributeDef(code, (name ?? "").Trim(), vals.ToArray());
        }

        var attrs = _attrRows.Select((r, i) => Parse(r.Code.Text, r.Name.Text, r.Values.Text, $"Атрибут №{i + 1}", 2)).ToList();
        var target = Parse(_tCode.Text, _tName.Text, _tValues.Text, "Целевой параметр", 2);
        return (attrs, target);
    }

    /// <summary>
    /// Применяет новую структуру к таблице примеров. Уже выбранные значения
    /// переносятся по коду атрибута и тексту значения.
    /// </summary>
    private void ApplyStructure()
    {
        var (attrs, target) = ParseStructure();

        var saved = _examples.Select(r => (
            Y: r.Y.SelectedItem as string,
            A: _sAttrs.Select((a, j) => (a.Code, Val: r.A[j].SelectedItem as string))
                      .ToDictionary(t => t.Code, t => t.Val))).ToList();

        _sAttrs = attrs;
        _sTarget = target;
        _examples.Clear();
        foreach (var s in saved)
        {
            var x = attrs.Select(a =>
                s.A.TryGetValue(a.Code, out var val) && val != null ? IndexOf(a.Values, val) : -1).ToArray();
            int y = s.Y != null ? IndexOf(target.Values, s.Y) : -1;
            _examples.Add(MakeExampleRow(x, y));
        }
        LayoutExamples();
    }

    private static int IndexOf(IReadOnlyList<string> list, string value)
    {
        for (int i = 0; i < list.Count; i++)
            if (list[i] == value) return i;
        return -1;
    }

    // ===================================================================== примеры
    private ExampleRow MakeExampleRow(int[] x, int y)
    {
        var row = new ExampleRow
        {
            Y = Combo(_sTarget.Values, y),
            A = _sAttrs.Select((a, j) => Combo(a.Values, j < x.Length ? x[j] : -1)).ToArray(),
            Del = new Button { Content = "✕", Padding = new Thickness(6, 2) },
        };
        row.Y.FontWeight = FontWeight.SemiBold;
        row.Del.Click += (_, _) =>
        {
            _examples.Remove(row);
            LayoutExamples();
        };
        return row;
    }

    private static ComboBox Combo(IReadOnlyList<string> values, int selected) => new()
    {
        ItemsSource = values.ToList(),
        SelectedIndex = selected,
        MinWidth = 72,
        FontSize = 12,
        Margin = new Thickness(1),
    };

    /// <summary>Перестраивает сетку таблицы: заголовок + строки примеров.</summary>
    private void LayoutExamples()
    {
        _exGrid.Children.Clear();
        _exGrid.RowDefinitions.Clear();
        _exGrid.ColumnDefinitions.Clear();

        int cols = 3 + _sAttrs.Count;   // №, Y, признаки..., удалить
        for (int c = 0; c < cols; c++) _exGrid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        for (int r = 0; r <= _examples.Count; r++) _exGrid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));

        void Put(Control ctrl, int r, int c)
        {
            Grid.SetRow(ctrl, r);
            Grid.SetColumn(ctrl, c);
            _exGrid.Children.Add(ctrl);
        }

        Control Head(string text, string tip)
        {
            var tb = new TextBlock { Text = text, FontWeight = FontWeight.Bold, Margin = new Thickness(4, 2), HorizontalAlignment = HorizontalAlignment.Center };
            ToolTip.SetTip(tb, tip);
            return tb;
        }

        Put(Head("№", "Номер примера"), 0, 0);
        Put(Head(_sTarget.Code, _sTarget.Name + " (решение)"), 0, 1);
        for (int j = 0; j < _sAttrs.Count; j++) Put(Head(_sAttrs[j].Code, _sAttrs[j].Name), 0, 2 + j);

        for (int i = 0; i < _examples.Count; i++)
        {
            var e = _examples[i];
            e.Num.Text = (i + 1).ToString();
            Put(e.Num, i + 1, 0);
            Put(e.Y, i + 1, 1);
            for (int j = 0; j < e.A.Length; j++) Put(e.A[j], i + 1, 2 + j);
            Put(e.Del, i + 1, cols - 1);
        }
    }

    /// <summary>Собирает DatasetModel из того, что введено в UI.</summary>
    private DatasetModel ReadDataset()
    {
        ApplyStructure();
        if (_examples.Count == 0) throw new InvalidOperationException("Добавьте хотя бы один пример.");
        var rows = new List<int[]>();
        var ys = new List<int>();
        for (int i = 0; i < _examples.Count; i++)
        {
            var e = _examples[i];
            if (e.Y.SelectedIndex < 0 || e.A.Any(c => c.SelectedIndex < 0))
                throw new InvalidOperationException($"Пример №{i + 1}: выберите все значения.");
            rows.Add(e.A.Select(c => c.SelectedIndex).ToArray());
            ys.Add(e.Y.SelectedIndex);
        }
        return new DatasetModel(_title.Text ?? "", _sAttrs, _sTarget, rows, ys);
    }

    // ===================================================================== построение
    private void BuildTree() => SafeRun(() =>
    {
        var ds = ReadDataset();

        var log = new StringBuilder();
        log.AppendLine($"ДАТАСЕТ: {ds.Title}");
        log.AppendLine("Признаки: " + string.Join("; ", ds.Attrs.Select(a =>
            $"{a.Code} — {a.Name} ({string.Join(", ", a.Values.Select((v, i) => $"{i}={v}"))})")));
        log.AppendLine($"Цель: {ds.Target.Code} — {ds.Target.Name} ({string.Join(", ", ds.Target.Values.Select((v, i) => $"{i}={v}"))})");
        log.AppendLine();
        log.AppendLine("ТАБЛИЦА ПРИМЕРОВ:");
        log.Append(Id3.TableText(ds));
        log.AppendLine();
        log.AppendLine("ПОСТРОЕНИЕ ДЕРЕВА (алгоритм ID3: в узел ставится признак с минимальной условной энтропией):");

        var root = Id3.Build(ds, log);
        log.AppendLine();
        log.AppendLine("ПОСТРОЕННОЕ ДЕРЕВО:");
        log.Append(Id3.TreeText(ds, root));

        var rules = Id3.Rules(root);
        _log.Text = log.ToString();
        _formula.Text = Id3.Summary(ds, root) + Environment.NewLine + Id3.Formulas(ds, rules);
        _treeHost.Content = TreeRenderer.Build(ds, root);
        _geoHost.Content = GeometryRenderer.Build(ds, root);
        _predHost.Content = BuildPredictPanel(ds, root);
        _tabs.SelectedIndex = 1;

        var (leaves, _, depth) = Id3.Stats(root);
        SetStatus($"Дерево построено: {leaves} листьев, {depth} ярусов, {rules.Count} правил.", false);
    });

    /// <summary>Прогноз для новой строки, которой нет в таблице.</summary>
    private Control BuildPredictPanel(DatasetModel ds, TreeNode root)
    {
        var panel = new StackPanel { Spacing = 8, Margin = new Thickness(12) };
        panel.Children.Add(new TextBlock
        {
            Text = "Задайте новый случай и получите решение по построенному дереву (модели):",
            FontWeight = FontWeight.SemiBold,
        });

        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,Auto") };
        var combos = new ComboBox[ds.Attrs.Count];
        for (int j = 0; j < ds.Attrs.Count; j++)
        {
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var name = new TextBlock { Text = $"{ds.Attrs[j].Name} ({ds.Attrs[j].Code}):", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 2, 10, 2) };
            combos[j] = Combo(ds.Attrs[j].Values, 0);
            combos[j].MinWidth = 160;
            Grid.SetRow(name, j);
            Grid.SetRow(combos[j], j);
            Grid.SetColumn(combos[j], 1);
            grid.Children.Add(name);
            grid.Children.Add(combos[j]);
        }
        panel.Children.Add(grid);

        var result = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 14 };
        var resultBox = new Border { Padding = new Thickness(10), CornerRadius = new CornerRadius(6), Child = result };

        panel.Children.Add(Btn("Спрогнозировать", (_, _) =>
        {
            var x = combos.Select(c => Math.Max(0, c.SelectedIndex)).ToArray();
            var (cls, path, leaf) = Id3.Explain(ds, root, x);
            int match = Enumerable.Range(0, ds.Y.Count).FirstOrDefault(i => ds.X[i].SequenceEqual(x), -1);
            result.Text =
                $"{ds.Target.Name}: {ds.Target.Values[cls]}\n\n" +
                $"Путь по дереву: {(path.Count == 0 ? "корень" : string.Join("  →  ", path))}  →  {ds.Target.Code} = {ds.Target.Values[cls]}\n" +
                (leaf.Empty ? "Примеров с таким путём в таблице не было — ответ по большинству в родительском узле.\n" : "") +
                (match >= 0
                    ? $"Такая строка есть в таблице: пример №{match + 1} (эксперт: {ds.Target.Values[ds.Y[match]]})."
                    : "Такой строки в таблице нет — это прогноз модели для нового, неизвестного эксперту случая.");
            resultBox.Background = Palette.Class(cls);
        }));
        panel.Children.Add(resultBox);
        return panel;
    }

    // ===================================================================== вспомогательное
    private void ClearResults()
    {
        _log.Text = "";
        _formula.Text = "";
        _treeHost.Content = null;
        _geoHost.Content = null;
        _predHost.Content = null;
    }

    private void SafeRun(Action action)
    {
        try { action(); }
        catch (Exception ex) { SetStatus("Ошибка: " + ex.Message, true); }
    }

    private void SetStatus(string text, bool error)
    {
        _status.Text = text;
        _status.Foreground = error ? Brushes.Red : Brushes.DarkGreen;
    }

    private static Button Btn(string text, EventHandler<RoutedEventArgs> onClick)
    {
        var b = new Button { Content = text, HorizontalAlignment = HorizontalAlignment.Left };
        b.Click += onClick;
        return b;
    }

    private static TextBlock Lbl(string text) => new() { Text = text, VerticalAlignment = VerticalAlignment.Center };

    private static TextBlock Section(string text) => new()
    {
        Text = text,
        FontSize = 15,
        FontWeight = FontWeight.Bold,
        Margin = new Thickness(0, 10, 0, 0),
    };

    private static TextBlock Hint(string text) => new()
    {
        Text = text,
        Foreground = Brushes.Gray,
        TextWrapping = TextWrapping.Wrap,
        FontSize = 12,
    };

    private static TextBox ReadOnlyText()
    {
        var tb = new TextBox
        {
            IsReadOnly = true,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.NoWrap,
            FontFamily = Mono,
            FontSize = 13,
        };
        ScrollViewer.SetHorizontalScrollBarVisibility(tb, ScrollBarVisibility.Auto);
        ScrollViewer.SetVerticalScrollBarVisibility(tb, ScrollBarVisibility.Auto);
        return tb;
    }

    private static ScrollViewer Scroll(Control content) => new()
    {
        Content = content,
        HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
    };
}
