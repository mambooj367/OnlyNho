using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace OnlyNho;

sealed class PointJson : JsonConverter<P>
{
    public override P Read(ref Utf8JsonReader r, Type t, JsonSerializerOptions o)
    {
        if (r.TokenType != JsonTokenType.StartArray || !r.Read())
            throw new JsonException();
        var x = r.GetDouble();
        r.Read();
        var y = r.GetDouble();
        if (!r.Read() || r.TokenType != JsonTokenType.EndArray || !double.IsFinite(x + y) ||
           Math.Abs(x) > 1e8 || Math.Abs(y) > 1e8)
            throw new JsonException();
        return new P(x, y);
    }
    public override void Write(Utf8JsonWriter w, P p, JsonSerializerOptions o)
    {
        w.WriteStartArray();
        w.WriteNumberValue(p.X);
        w.WriteNumberValue(p.Y);
        w.WriteEndArray();
    }
}

readonly record struct View(double X, double Y, double Scale)
{
    public static View Default => new(0, 0, 1);
    public P World(P p) => (p - new P(X, Y)) / Scale;
    public P Screen(P p) => p * Scale + new P(X, Y);
    public Rect Screen(Rect r) => new(Screen(r.TopLeft), Screen(r.BottomRight));
    public View At(P screen, double scale)
    {
        var origin = screen - World(screen) * scale;
        return new(origin.X, origin.Y, scale);
    }
    public View Shift(P delta) => this with { X = X + delta.X, Y = Y + delta.Y };
    [JsonIgnore] public bool Valid => Scale >= .001 && Scale <= 10 && double.IsFinite(X + Y) && Math.Max(Math.Abs(X), Math.Abs(Y)) < 1e10;
}

sealed record Cut(P From, P To, double Size, string Shape, double[]? Transform = null);
sealed record Item
{
    public string Kind { get; init; } = "";
    public string Id { get; init; } = Guid.NewGuid().ToString("N");
    public string Color { get; init; } = "expert";
    public double Width { get; init; }
    public double Height { get; init; }
    public double X { get; init; }
    public double Y { get; init; }
    public double[]? Transform { get; init; }
    public P[]? Points { get; init; }
    public Cut[]? Cuts { get; init; }
    public double[][][]? ClipLayers { get; init; }
    public int Rows { get; init; }
    public int Columns { get; init; }
    public double LineWidth { get; init; }
    public string? Text { get; init; }
    public string?[]? TextColors { get; init; }
    public string? FontFamily { get; init; }
    public int FontSize { get; init; } = 20;
    public string? Src { get; init; }
    [JsonIgnore] public int Size => FontSize == 0 ? 20 : FontSize;
    [JsonIgnore] public Matrix Matrix => MatrixOf(Transform);
    [JsonIgnore] public Rect Box => new(X, Y, Width, Height);
    // Erasing and culling can query the same box hundreds of times per second.
    sealed record WorldBox(Rect Value);
    static readonly ConditionalWeakTable<Item, WorldBox> boxes = new();
    [JsonIgnore] public Rect Bounds => boxes.GetValue(this, static i => new WorldBox(i.LocalBounds.TransformToAABB(i.Matrix))).Value;
    [JsonIgnore]
    public Rect LocalBounds
    {
        get
        {
            if (Kind != "ink")
                return Box;
            if (ClipLayers is { Length: > 0 })
                return ClipLayers[^1].Select(r => new Rect(r[0], r[1], r[2], r[3])).Aggregate((a, b) => a.Union(b));
            return Ink.PathFor(Points!).Bounds.ToRect().Inflate(Width / 2);
        }
    }
    public static Matrix MatrixOf(double[]? t) => t == null ? Matrix.Identity : new Matrix(t[0], t[1], t[2], t[3], t[4], t[5]);
    public static double[] ArrayOf(Matrix m) => [m.M11, m.M12, m.M21, m.M22, m.M31, m.M32];
    public Item Apply(Matrix m) => this with { Transform = ArrayOf(Matrix * m) };
    public Item Move(P d) => Kind != "ink" && Transform == null ? this with { X = X + d.X, Y = Y + d.Y } : Apply(Matrix.CreateTranslation(d.X, d.Y));
    public static Rect Extent(IEnumerable<Item> items) => items.Select(x => x.Bounds).DefaultIfEmpty().Aggregate((a, b) => a.Union(b));
    public Item TextChanged(string text)
    {
        var old = Text ?? "";
        if (TextColors == null)
            return this with { Text = text };
        int i = 0, j = 0, n = Math.Min(old.Length, text.Length);
        while (i < n && old[i] == text[i])
            i++;
        while (i + j < n && old[^(j + 1)] == text[^(j + 1)])
            j++;
        var colors = new string?[text.Length];
        Array.Copy(TextColors, colors, i);
        Array.Copy(TextColors, old.Length - j, colors, text.Length - j, j);
        return this with { Text = text, TextColors = colors };
    }
}

sealed record Document(string Format, int Version, Item[] Items)
{
    public const int MaxBytes = 40 * 1024 * 1024;
    public const string Prefix = "onlynho-whiteboard:";
    public const string LegacyPrefix = "mambo-whiteboard:";
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new PointJson() },
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        NumberHandling = JsonNumberHandling.Strict
    };
    public static readonly string[] Fonts = ["Inter", "Arial", "Georgia", "Consolas"];
    public static byte[] Encode(Item[] items)
    {
        var data = JsonSerializer.SerializeToUtf8Bytes(new Document("onlynho-whiteboard", 1, items), Json);
        if (data.Length > MaxBytes)
            throw new InvalidDataException("40 MiB");
        return data;
    }
    public static Item[] Decode(ReadOnlySpan<byte> data)
    {
        if (data.Length > MaxBytes)
            throw new InvalidDataException();
        var doc = JsonSerializer.Deserialize<Document>(data, Json);
        if (doc is not { Format: "onlynho-whiteboard" or "mambo-whiteboard", Version: 1, Items: not null })
            throw new InvalidDataException();
        Validate(doc.Items);
        return doc.Items;
    }

    public static void Validate(Item[] items)
    {
        static bool Length(double n, bool text = false) =>
            n > 0 && n <= (text ? 1_000_000 : 16000); // Up to 4000 lines at 128 px.
        static bool Valid(double x) => Math.Abs(x) <= 1e8;
        static bool MatrixOk(double[]? a) => a == null || (a.Length == 6 && a.All(Valid));
        var ids = new HashSet<string>();
        foreach (var i in items)
        {
            if (i == null || string.IsNullOrEmpty(i.Id) || !ids.Add(i.Id) || !Length(i.Width, i.Kind == "text") || !MatrixOk(i.Transform)
                || (i.Kind != "image" && !Tones.Valid(i.Color)))
                throw new InvalidDataException();
            if (i.Kind == "ink")
            {
                if (i.Points is not { Length: > 0 } || i.Cuts?.Any(c => c == null || !Length(c.Size) ||
                   c.Shape is not ("square" or "round") || !MatrixOk(c.Transform)) == true ||
                   i.ClipLayers?.Any(l => l is not { Length: > 0 } || l.Any(r => r is not { Length: 4 } || !r.All(Valid) || r[2] <= 0 || r[3] <= 0)) == true)
                    throw new InvalidDataException();
                continue;
            }
            if (!Length(i.Height, i.Kind == "text") || !Valid(i.X) || !Valid(i.Y))
                throw new InvalidDataException();
            switch (i.Kind)
            {
                case "table" when i.Rows is >= 1 and <= 50 && i.Columns is >= 1 and <= 50 && Length(i.LineWidth):
                    break;
                case "text" when i.Text is { Length: <= 4000 } && (i.FontFamily == null || Fonts.Contains(i.FontFamily)) &&
                    i.Size is >= 8 and <= 128 && (i.TextColors == null || (i.TextColors.Length == i.Text.Length &&
                    i.TextColors.All(c => c == null || Tones.Valid(c)))):
                    break;
                case "image" when i.Src != null && Regex.IsMatch(i.Src, @"^data:image/(png|jpeg|gif|webp);base64,"):
                    Ink.Image(i.Src);
                    break;
                default:
                    throw new InvalidDataException();
            }
        }
    }
}

sealed class History
{
    public Item[] Items { get; private set; } = [];
    readonly LinkedList<Item[]> past = new();
    readonly Stack<Item[]> future = new();
    int references;
    public bool CanUndo => past.Count > 0;
    public bool CanRedo => future.Count > 0;
    public void Load(Item[] items) { Items = items; past.Clear(); future.Clear(); references = 0; }
    public void Commit(Item[] items)
    {
        if (items == Items)
            return;
        future.Clear();
        past.AddLast(Items);
        references += Items.Length;
        Items = items;
        while (past.Count > 512 || (references > 2_000_000 && past.Count > 1))
        {
            references -= past.First!.Value.Length;
            past.RemoveFirst();
        }
    }
    public void Replay(bool redo)
    {
        if (redo && CanRedo)
        { past.AddLast(Items); references += Items.Length; Items = future.Pop(); }
        if (!redo && CanUndo)
        { future.Push(Items); Items = past.Last!.Value; references -= Items.Length; past.RemoveLast(); }
    }
}

static class Tones
{
    public static readonly Dictionary<string, string> All = new()
    {
        ["newbie"] = "#988f81",
        ["grandmaster"] = "#ff7474",
        ["master"] = "#ff981a",
        ["gold"] = "#f3ca72",
        ["lime"] = "#d8e27c",
        ["pupil"] = "#72ff72",
        ["specialist"] = "#57fcf2",
        ["sky"] = "#84c8f6",
        ["expert"] = "#80aaff",
        ["indigo"] = "#a99cf5",
        ["candidate"] = "#ff83ff",
        ["rose"] = "#f699b6"
    };
    public static bool Valid(string? s) => s != null && (All.ContainsKey(s) || Regex.IsMatch(s, "^#[0-9a-fA-F]{6}$"));
    public static string Hex(string tone) => All.GetValueOrDefault(tone, tone);
    static readonly Dictionary<string, SKColor> inks = All.ToDictionary(pair => pair.Key, pair => SKColor.Parse(pair.Value));
    public static SKColor Get(string tone) => inks.TryGetValue(tone, out var c) ? c : SKColor.Parse(tone);
}
