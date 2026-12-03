using System.Globalization;
using System.Text;

namespace TreeBuilder;

/// <summary>
/// Узел дерева решений.
///   внутренний узел: Attr = номер признака-вопроса, Children[код значения] = поддерево;
///   лист:            Leaf = код класса (ответ).
/// Idx — номера примеров таблицы, дошедших до узла.
/// </summary>
public sealed class TreeNode
{
    public List<int> Idx { get; init; } = new();
    public int Majority { get; init; }                 // самый частый класс среди Idx
    public int? Leaf { get; set; }                     // код класса, если это лист
    public bool Empty { get; set; }                    // лист пустой ветви (примеров нет)
    public bool Conflict { get; set; }                 // лист с противоречивыми примерами
    public int Attr { get; set; } = -1;                // признак-вопрос внутреннего узла
    public SortedDictionary<int, TreeNode> Children { get; } = new();
    public bool IsLeaf => Leaf.HasValue;
}

/// <summary>Условие «признак Attr принимает одно из значений Values».</summary>
public sealed record Condition(int Attr, IReadOnlyList<int> Values);

/// <summary>Правило-конъюнкция: ЕСЛИ все условия Conds, ТО класс Cls.</summary>
public sealed record Rule(IReadOnlyList<Condition> Conds, int Cls);

/// <summary>
/// Алгоритм ID3:
///  1) в узел ставится признак, после ответа на который остаётся минимальная
///     неопределённость (условная энтропия Шеннона) — то есть самый информативный;
///  2) примеры раскладываются по ветвям по значениям этого признака;
///  3) для каждой ветви алгоритм повторяется с оставшимися признаками;
///  4) ветвь заканчивается листом, когда все её примеры имеют один ответ (энтропия 0).
/// </summary>
public static class Id3
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    public static string F(double v, int digits = 3) => v.ToString("F" + digits, Inv);

    // ------------------------------------------------------------------ энтропия
    /// <summary>H = -Σ p_j·log2(p_j), где p_j — доля примеров класса j.</summary>
    public static double Entropy(IReadOnlyCollection<int> labels)
    {
        int n = labels.Count;
        if (n == 0) return 0.0;
        double h = 0.0;
        foreach (var g in labels.GroupBy(l => l))
        {
            double p = (double)g.Count() / n;
            h -= p * Math.Log2(p);
        }
        return Math.Abs(h); // убираем «-0»
    }

    /// <summary>Самый частый класс; при равенстве — встретившийся раньше.</summary>
    public static int MajorityOf(IReadOnlyList<int> labels)
    {
        var counts = new Dictionary<int, int>();
        var order = new List<int>();
        foreach (int l in labels)
        {
            if (!counts.ContainsKey(l)) { counts[l] = 0; order.Add(l); }
            counts[l]++;
        }
        int best = order[0];
        foreach (int l in order)
            if (counts[l] > counts[best]) best = l;
        return best;
    }

    private static string Counts(DatasetModel ds, IEnumerable<int> labels) =>
        string.Join(",", labels.GroupBy(l => l).OrderBy(g => g.Key)
            .Select(g => $"{ds.Target.Values[g.Key]}:{g.Count()}"));

    // ------------------------------------------------------------------ построение
    /// <summary>Строит дерево; ход расчёта (энтропии всех кандидатов) пишет в log.</summary>
    public static TreeNode Build(DatasetModel ds, StringBuilder log)
    {
        var idx = Enumerable.Range(0, ds.Y.Count).ToList();
        var attrs = Enumerable.Range(0, ds.Attrs.Count).ToList();
        log.AppendLine($"Исходная энтропия таблицы H({ds.Target.Code}) = {F(Entropy(ds.Y.ToList()))} бит " +
                       $"(максимум для {ds.Target.N} классов: log2({ds.Target.N}) = {F(Math.Log2(ds.Target.N))})");
        return BuildNode(ds, idx, attrs, new List<(int Attr, int Val)>(), log);
    }

    private static TreeNode BuildNode(DatasetModel ds, List<int> idx, List<int> attrs,
                                      List<(int Attr, int Val)> path, StringBuilder log)
    {
        var labels = idx.Select(i => ds.Y[i]).ToList();
        int majority = MajorityOf(labels);
        var node = new TreeNode { Idx = idx, Majority = majority };

        // Условие остановки: все ответы одинаковые (энтропия 0) или вопросы закончились
        // (тогда в данных противоречие — одинаковые признаки, разные ответы).
        bool pure = labels.Distinct().Count() == 1;
        if (pure || attrs.Count == 0)
        {
            node.Leaf = majority;
            node.Conflict = !pure;
            return node;
        }

        string where = path.Count == 0
            ? "корень"
            : string.Join(" & ", path.Select(p => ds.Cond(p.Attr, new[] { p.Val })));
        double hY = Entropy(labels);
        log.AppendLine();
        log.AppendLine($"Узел [{where}]  примеры [{string.Join(", ", idx.Select(i => i + 1))}]  " +
                       $"H(Y)={F(hY)} бит  ({Counts(ds, labels)})");

        // Испытываем каждый оставшийся признак в роли узла и считаем
        // условную энтропию H(Y|A) = Σ (n_v / n) · H(ветви v).
        int best = -1;
        double bestH = double.MaxValue;
        foreach (int a in attrs)
        {
            var attr = ds.Attrs[a];
            double h = 0.0;
            var parts = new List<string>();
            for (int v = 0; v < attr.N; v++)
            {
                var sub = idx.Where(i => ds.X[i][a] == v).Select(i => ds.Y[i]).ToList();
                double hv = Entropy(sub);
                h += (double)sub.Count / idx.Count * hv;
                parts.Add($"{attr.Values[v]}:{sub.Count}пр/{F(hv, 2)}");
            }
            log.AppendLine($"   испытываем {attr.Code,4}: {string.Join("; ", parts)}  " +
                           $"-> H(Y|{attr.Code})={F(h)}, прирост={F(hY - h)}");
            if (h < bestH - 1e-12) { best = a; bestH = h; } // при равенстве — первый по порядку
        }
        log.AppendLine($"   ВЫБРАН узел {ds.Attrs[best].Code} (минимальная неопределённость {F(bestH)} бит)");

        // Ветвление по значениям выбранного признака; признак дальше не используется.
        node.Attr = best;
        var rest = attrs.Where(a => a != best).ToList();
        for (int v = 0; v < ds.Attrs[best].N; v++)
        {
            var sub = idx.Where(i => ds.X[i][best] == v).ToList();
            if (sub.Count > 0)
            {
                var nextPath = new List<(int Attr, int Val)>(path) { (best, v) };
                node.Children[v] = BuildNode(ds, sub, rest, nextPath, log);
            }
            else
            {
                // Пустая ветвь: примеров нет — ответ по большинству родителя.
                node.Children[v] = new TreeNode { Idx = new List<int>(), Majority = majority, Leaf = majority, Empty = true };
            }
        }
        return node;
    }

    // ------------------------------------------------------------------ использование дерева
    /// <summary>Ответ дерева: спуск от корня по значениям признаков объекта.</summary>
    public static int Predict(TreeNode node, int[] x)
    {
        while (!node.IsLeaf) node = node.Children[x[node.Attr]];
        return node.Leaf!.Value;
    }

    /// <summary>Ответ дерева и пройденный путь (для объяснения прогноза).</summary>
    public static (int Cls, List<string> Path, TreeNode Leaf) Explain(DatasetModel ds, TreeNode node, int[] x)
    {
        var path = new List<string>();
        while (!node.IsLeaf)
        {
            path.Add(ds.Cond(node.Attr, new[] { x[node.Attr] }));
            node = node.Children[x[node.Attr]];
        }
        return (node.Leaf!.Value, path, node);
    }

    /// <summary>(листьев, внутренних вершин, ярусов).</summary>
    public static (int Leaves, int Internal, int Depth) Stats(TreeNode node)
    {
        if (node.IsLeaf) return (1, 0, 0);
        int l = 0, i = 0, d = 0;
        foreach (var ch in node.Children.Values)
        {
            var s = Stats(ch);
            l += s.Leaves; i += s.Internal; d = Math.Max(d, s.Depth);
        }
        return (l, i + 1, d + 1);
    }

    /// <summary>Признаки, использованные деревом, по ярусам (обход в ширину) — порядок важности.</summary>
    public static List<int> UsedAttrs(TreeNode root)
    {
        var order = new List<int>();
        var queue = new Queue<TreeNode>();
        queue.Enqueue(root);
        while (queue.Count > 0)
        {
            var n = queue.Dequeue();
            if (n.IsLeaf) continue;
            if (!order.Contains(n.Attr)) order.Add(n.Attr);
            foreach (var ch in n.Children.Values) queue.Enqueue(ch);
        }
        return order;
    }

    // ------------------------------------------------------------------ правила и формулы
    /// <summary>
    /// Пути «корень → лист» как конъюнкции. Соседние листья одного класса
    /// объединяются: (К=неизвестная)|(К=хорошая) → (К∈{неизвестная,хорошая}).
    /// </summary>
    public static List<Rule> Rules(TreeNode root) => RulesRec(root, new List<Condition>());

    private static List<Rule> RulesRec(TreeNode node, List<Condition> path)
    {
        if (node.IsLeaf) return new List<Rule> { new Rule(path.ToList(), node.Leaf!.Value) };

        var byCls = new Dictionary<int, List<int>>();
        foreach (var (v, ch) in node.Children)
        {
            if (!ch.IsLeaf) continue;
            int c = ch.Leaf!.Value;
            if (!byCls.TryGetValue(c, out var list)) byCls[c] = list = new List<int>();
            list.Add(v);
        }

        var result = new List<Rule>();
        var done = new HashSet<int>();
        foreach (var (v, ch) in node.Children)
        {
            if (ch.IsLeaf)
            {
                int c = ch.Leaf!.Value;
                if (!done.Add(c)) continue;
                var conds = new List<Condition>(path) { new Condition(node.Attr, byCls[c]) };
                result.Add(new Rule(conds, c));
            }
            else
            {
                var next = new List<Condition>(path) { new Condition(node.Attr, new[] { v }) };
                result.AddRange(RulesRec(ch, next));
            }
        }
        return result;
    }

    private static string Term(DatasetModel ds, Rule r, string and) =>
        string.Join(and, r.Conds.Select(c => ds.Cond(c.Attr, c.Values)));

    /// <summary>Логическая функция, продукционные правила и числовая запись.</summary>
    public static string Formulas(DatasetModel ds, List<Rule> rules)
    {
        var sb = new StringBuilder();
        // Классы по убыванию кода, внутри — в порядке обхода дерева.
        var groups = rules.Select((r, i) => (r, i))
                          .OrderByDescending(t => t.r.Cls).ThenBy(t => t.i)
                          .GroupBy(t => t.r.Cls, t => t.r)
                          .ToList();

        sb.AppendLine("ЛОГИЧЕСКАЯ ФУНКЦИЯ (& — И, | — ИЛИ):");
        var parts = groups.Select(g =>
            $"'{ds.Target.Values[g.Key]}' & ( {string.Join(" | ", g.Select(r => "[" + Term(ds, r, " & ") + "]"))} )");
        sb.AppendLine($"  {ds.Target.Code} = " + string.Join("\n      | ", parts));

        sb.AppendLine();
        sb.AppendLine("ПО КЛАССАМ (дизъюнктивная нормальная форма):");
        foreach (var g in groups)
            sb.AppendLine($"  {ds.Target.Code} = {ds.Target.Values[g.Key]}  ⇔  " +
                          string.Join("  ∨  ", g.Select(r => Term(ds, r, " ∧ "))));

        sb.AppendLine();
        sb.AppendLine("ПРОДУКЦИОННЫЕ ПРАВИЛА:");
        int k = 1;
        foreach (var g in groups)
            foreach (var r in g)
                sb.AppendLine($"  {k++,2}. ЕСЛИ {Term(ds, r, " И ")} ТО {ds.Target.Code} = {ds.Target.Values[r.Cls]}");

        sb.AppendLine();
        sb.AppendLine("ЧИСЛОВАЯ ЗАПИСЬ (предикат [условие] = 1/0, И → *, ИЛИ → +, класс → его код):");
        var numeric = groups.Where(g => g.Key != 0).Select(g =>
            $"{g.Key}*(" + string.Join(" + ", g.Select(r => Term(ds, r, "*"))) + ")");
        sb.AppendLine($"  {ds.Target.Code} = {string.Join(" + ", numeric)}");
        sb.AppendLine("  коды: " + string.Join(", ", ds.Target.Values.Select((v, i) => $"{i}={v}")) +
                      $" (код 0 — «{ds.Target.Values[0]}» — получается, когда ни одно слагаемое не сработало)");

        int literals = rules.Sum(r => r.Conds.Count);
        sb.AppendLine();
        sb.AppendLine($"Сложность закона: {rules.Count} конъюнкций, {literals} литералов (переменная=значение).");
        return sb.ToString();
    }

    /// <summary>Итоговые характеристики дерева: размер, сжатие, важность признаков, противоречия.</summary>
    public static string Summary(DatasetModel ds, TreeNode root)
    {
        var sb = new StringBuilder();
        var (leaves, internals, depth) = Stats(root);
        int n = ds.Y.Count;
        var used = UsedAttrs(root);
        var unused = Enumerable.Range(0, ds.Attrs.Count).Where(a => !used.Contains(a)).ToList();
        int correct = Enumerable.Range(0, n).Count(i => Predict(root, ds.X[i]) == ds.Y[i]);

        sb.AppendLine($"ДЕРЕВО: листьев {leaves}, внутренних вершин {internals}, всего вершин {leaves + internals}, ярусов {depth}.");
        sb.AppendLine($"Эффективность сжатия: ({n} - {leaves}) / {n} = {(n - leaves) * 100.0 / Math.Max(1, n):F0}%  " +
                      $"(полное пространство признаков — {ds.SpaceSize()} клеток).");
        sb.AppendLine("Важность признаков (по ярусам): " +
                      (used.Count == 0 ? "—" : string.Join(" → ", used.Select(a => ds.Attrs[a].Name))));
        sb.AppendLine("Не влияют на решение: " +
                      (unused.Count == 0 ? "—" : string.Join(", ", unused.Select(a => ds.Attrs[a].Name))));
        sb.AppendLine($"Точность дерева на таблице: {correct}/{n}.");

        // Противоречия: одинаковые признаки — разные ответы.
        var conflicts = Enumerable.Range(0, n)
            .GroupBy(i => string.Join(",", ds.X[i]))
            .Where(g => g.Select(i => ds.Y[i]).Distinct().Count() > 1)
            .Select(g => "{" + string.Join(",", g.Select(i => i + 1)) + "}")
            .ToList();
        if (conflicts.Count > 0)
            sb.AppendLine("ВНИМАНИЕ: противоречивые примеры (одинаковые признаки, разные ответы): " +
                          string.Join(" ", conflicts) + " — нужен дополнительный признак.");
        return sb.ToString();
    }

    /// <summary>Дерево текстом «лесенкой».</summary>
    public static string TreeText(DatasetModel ds, TreeNode root)
    {
        var sb = new StringBuilder();
        void Rec(TreeNode node, string indent, string label)
        {
            if (node.IsLeaf)
            {
                string extra = node.Empty ? "   (пустая ветвь, по большинству)"
                    : $"   примеры [{string.Join(", ", node.Idx.Select(i => i + 1))}]" +
                      (node.Conflict ? " (противоречие)" : "");
                sb.AppendLine($"{indent}{label} -> {ds.Target.Code} = {ds.Target.Values[node.Leaf!.Value]}{extra}");
                return;
            }
            var attr = ds.Attrs[node.Attr];
            sb.AppendLine($"{indent}{label} -> [{attr.Name}]");
            foreach (var (v, ch) in node.Children)
                Rec(ch, indent + "    ", $"{attr.Code}={attr.Values[v]}");
        }
        Rec(root, "", "КОРЕНЬ");
        return sb.ToString();
    }

    /// <summary>Исходная таблица текстом.</summary>
    public static string TableText(DatasetModel ds)
    {
        var headers = new List<string> { "№", ds.Target.Code };
        headers.AddRange(ds.Attrs.Select(a => a.Code));
        var rows = new List<List<string>>();
        for (int i = 0; i < ds.Y.Count; i++)
        {
            var r = new List<string> { (i + 1).ToString(), ds.Target.Values[ds.Y[i]] };
            r.AddRange(ds.Attrs.Select((a, j) => a.Values[ds.X[i][j]]));
            rows.Add(r);
        }
        var widths = headers.Select((h, c) => Math.Max(h.Length, rows.Count == 0 ? 0 : rows.Max(r => r[c].Length)) + 2).ToList();
        var sb = new StringBuilder();
        sb.AppendLine(string.Concat(headers.Select((h, c) => h.PadLeft(widths[c]))));
        foreach (var r in rows) sb.AppendLine(string.Concat(r.Select((s, c) => s.PadLeft(widths[c]))));
        return sb.ToString();
    }
}
