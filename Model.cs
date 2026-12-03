namespace TreeBuilder;

/// <summary>
/// Признак (атрибут) датасета или целевой параметр Y.
/// Внутри алгоритма значения хранятся целыми кодами 0, 1, 2, ... —
/// это индексы в списке Values. Например, для «Дохода»: 0 → "0-15", 1 → "15-35", 2 → ">35".
/// </summary>
public sealed class AttributeDef
{
    public string Code { get; }                  // краткое обозначение для формул (Дд, К, ...)
    public string Name { get; }                  // полное имя для дерева (Доход, ...)
    public IReadOnlyList<string> Values { get; } // возможные значения; индекс = код
    public int N => Values.Count;                // число значений = число ветвей узла

    public AttributeDef(string code, string name, params string[] values)
    {
        Code = code;
        Name = string.IsNullOrWhiteSpace(name) ? code : name;
        Values = values;
    }
}

/// <summary>
/// Таблица экспериментов:
/// X[i] — коды признаков i-го примера, Y[i] — решение эксперта (код класса).
/// </summary>
public sealed class DatasetModel
{
    public string Title { get; }
    public IReadOnlyList<AttributeDef> Attrs { get; }
    public AttributeDef Target { get; }
    public IReadOnlyList<int[]> X { get; }
    public IReadOnlyList<int> Y { get; }

    public DatasetModel(string title, IReadOnlyList<AttributeDef> attrs, AttributeDef target,
                        IReadOnlyList<int[]> rows, IReadOnlyList<int> y)
    {
        if (rows.Count != y.Count)
            throw new ArgumentException("Число строк rows не совпадает с длиной y.");
        for (int i = 0; i < rows.Count; i++)
        {
            if (rows[i].Length != attrs.Count)
                throw new ArgumentException($"Пример №{i + 1}: ожидается {attrs.Count} значений признаков.");
            for (int j = 0; j < attrs.Count; j++)
                if (rows[i][j] < 0 || rows[i][j] >= attrs[j].N)
                    throw new ArgumentException($"Пример №{i + 1}: недопустимый код у признака {attrs[j].Code}.");
            if (y[i] < 0 || y[i] >= target.N)
                throw new ArgumentException($"Пример №{i + 1}: недопустимый код целевого параметра.");
        }
        Title = title;
        Attrs = attrs;
        Target = target;
        X = rows;
        Y = y;
    }

    /// <summary>Текст условия: "(Дд=>35)" или "(К∈{неизвестная,хорошая})".</summary>
    public string Cond(int a, IReadOnlyList<int> values)
    {
        var attr = Attrs[a];
        return values.Count == 1
            ? $"({attr.Code}={attr.Values[values[0]]})"
            : $"({attr.Code}∈{{{string.Join(",", values.Select(v => attr.Values[v]))}}})";
    }

    /// <summary>Число клеток полного пространства признаков (произведение числа значений).</summary>
    public long SpaceSize() => Attrs.Aggregate(1L, (p, a) => p * a.N);
}

/// <summary>Готовые шаблоны датасетов.</summary>
public static class Templates
{
    public static readonly string[] Names =
    {
        "Кредиты",
        "Приём абитуриентов в вуз",
        "Пустой шаблон",
    };

    public static DatasetModel Get(int index) => index switch
    {
        0 => Credit(),
        1 => Admission(),
        _ => Empty(),
    };

    /// <summary>Риск невозврата кредита — 14 примеров, 4 признака, 3 класса.</summary>
    public static DatasetModel Credit() => new(
        "Риск невозврата кредита",
        attrs: new[]
        {
            new AttributeDef("К", "Кредитная история", "плохая", "неизвестная", "хорошая"),
            new AttributeDef("Дг", "Долг", "высокий", "низкий"),
            new AttributeDef("П", "Поручительство", "нет", "адекватное"),
            new AttributeDef("Дд", "Доход", "0-15", "15-35", ">35"),
        },
        target: new AttributeDef("Риск", "Риск невозврата", "Низкий", "Средний", "Высокий"),
        //                К  Дг П  Дд
        rows: new[]
        {
            new[] { 0, 0, 0, 0 }, new[] { 1, 0, 0, 1 }, new[] { 1, 1, 0, 1 }, new[] { 1, 1, 0, 0 },
            new[] { 1, 1, 0, 2 }, new[] { 1, 0, 1, 2 }, new[] { 0, 1, 0, 0 }, new[] { 0, 1, 1, 2 },
            new[] { 2, 1, 0, 2 }, new[] { 2, 0, 1, 2 }, new[] { 2, 0, 0, 0 }, new[] { 2, 0, 0, 1 },
            new[] { 2, 0, 0, 2 }, new[] { 0, 0, 0, 1 },
        },
        y: new[] { 2, 2, 1, 2, 0, 0, 2, 1, 0, 0, 2, 1, 0, 2 });

    /// <summary>Решение приёмной комиссии — 24 примера, 8 признаков, 5 классов.</summary>
    public static DatasetModel Admission() => new(
        "Решение приёмной комиссии вуза",
        attrs: new[]
        {
            new AttributeDef("Экз", "Балл экзамена", "низкий", "средний", "высокий"),
            new AttributeDef("Ол", "Диплом олимпиады", "нет", "есть"),
            new AttributeDef("Ат", "Средний балл аттестата", "3", "4", "5"),
            new AttributeDef("Пф", "Портфолио", "слабое", "сильное"),
            new AttributeDef("Соб", "Собеседование", "не пройдено", "пройдено"),
            new AttributeDef("Яз", "Языковой сертификат", "нет", "есть"),
            new AttributeDef("Рег", "Регион", "местный", "иногородний"),
            new AttributeDef("Рек", "Рекомендательное письмо", "нет", "есть"),
        },
        target: new AttributeDef("Реш", "Решение комиссии",
            "Бюджет", "Скидка", "Платное", "Лист ожидания", "Отказ"),
        //                Экз Ол Ат Пф Соб Яз Рег Рек
        rows: new[]
        {
            new[] { 0, 1, 2, 1, 0, 0, 1, 1 }, new[] { 0, 0, 2, 0, 0, 1, 0, 0 }, new[] { 1, 0, 0, 0, 1, 0, 0, 0 },
            new[] { 0, 0, 2, 1, 1, 0, 0, 1 }, new[] { 1, 0, 0, 0, 1, 0, 1, 0 }, new[] { 0, 0, 1, 0, 1, 1, 1, 0 },
            new[] { 1, 0, 1, 1, 1, 1, 1, 0 }, new[] { 0, 1, 2, 0, 0, 1, 1, 0 }, new[] { 1, 0, 0, 0, 1, 1, 0, 0 },
            new[] { 2, 0, 2, 0, 1, 1, 1, 0 }, new[] { 0, 1, 2, 0, 1, 1, 1, 0 }, new[] { 1, 0, 0, 1, 1, 1, 1, 1 },
            new[] { 1, 1, 2, 1, 0, 0, 1, 0 }, new[] { 2, 0, 0, 0, 0, 1, 0, 0 }, new[] { 0, 0, 0, 0, 1, 1, 1, 1 },
            new[] { 2, 1, 2, 1, 0, 1, 0, 1 }, new[] { 1, 0, 2, 1, 1, 1, 0, 1 }, new[] { 0, 1, 2, 0, 1, 0, 0, 0 },
            new[] { 0, 1, 1, 1, 0, 1, 0, 0 }, new[] { 1, 0, 2, 1, 0, 1, 0, 0 }, new[] { 0, 0, 2, 0, 1, 0, 0, 0 },
            new[] { 0, 0, 1, 1, 1, 0, 1, 1 }, new[] { 2, 0, 2, 1, 1, 1, 0, 1 }, new[] { 2, 0, 0, 0, 1, 1, 1, 1 },
        },
        // Бюджет=0 Скидка=1 Платное=2 Лист ожидания=3 Отказ=4
        y: new[] { 4, 4, 2, 3, 2, 2, 1, 4, 2, 0, 0, 1, 4, 4, 2, 4, 1, 0, 4, 4, 3, 3, 0, 1 });

    /// <summary>Пустая заготовка для своего датасета.</summary>
    public static DatasetModel Empty() => new(
        "Новый датасет",
        attrs: new[]
        {
            new AttributeDef("x1", "Признак 1", "нет", "да"),
            new AttributeDef("x2", "Признак 2", "низкий", "средний", "высокий"),
        },
        target: new AttributeDef("Y", "Решение", "нет", "да"),
        rows: new[] { new[] { 0, 0 } },
        y: new[] { 0 });
}
