namespace OnlyNho;

static class MathSymbols
{
    public const string Font = "avares://OnlyNho/Assets/Fonts#DejaVu Sans";
    // Keep the serialized font names compatible with Windows boards.
    public static readonly string[] FontLabels = OperatingSystem.IsLinux()
        ? ["Inter", "Sans", "Serif", "Mono"] : Document.Fonts;
    static readonly FontFamily Family = new(Font);
    // Cache the composite families so typing never creates a new font collection.
    static readonly Dictionary<string, FontFamily> editorFonts = Document.Fonts.ToDictionary(name => name, name =>
    {
        string primary = name switch
        {
            "Inter" => "avares://Avalonia.Fonts.Inter/Assets#Inter",
            "Consolas" when OperatingSystem.IsLinux() => "avares://OnlyNho/Assets/Fonts#DejaVu Sans Mono",
            "Georgia" when OperatingSystem.IsLinux() => "avares://OnlyNho/Assets/Fonts#DejaVu Serif",
            "Arial" when OperatingSystem.IsLinux() => Font,
            "Consolas" when !OperatingSystem.IsWindows() => "DejaVu Sans Mono",
            _ => name
        };
        return primary == Font ? Family : new FontFamily(primary + ", " + Font);
    });
    public static FontFamily EditorFont(string? name) => editorFonts[name ?? "Inter"];

    public sealed record Group(string Vietnamese, string EnglishName, string Signs, string Commands)
    {
        public string Title => T(Vietnamese, EnglishName);
        public string[] Keys { get; } = Commands.Split(' ');
    }

    // Each row corresponds to ten buttons. Commands are case sensitive for Greek letters.
    public static readonly Group[] Groups =
    [
        new("Cơ bản", "Basic",
            "±∓×÷−⋅√∛∞π" + "≠≈≤≥≡≅∼∝≪≫" + "°∠⊥∥△½⅓⅔¼¾",
            "pm mp times div minus cdot sqrt cbrt infty pi " +
            "ne approx le ge equiv cong sim propto ll gg " +
            "degree angle perp parallel triangle half third twothirds quarter threequarters"),
        new("Tập hợp", "Sets",
            "∈∉∋∅⊂⊃⊆⊇∪∩" + "ℕℤℚℝℂ∀∃∄∧∨" + "¬⇒⇔→←↔↦∴∵∖",
            "in notin ni emptyset subset supset subseteq supseteq cup cap " +
            "N Z Q R C forall exists nexists land lor " +
            "neg implies iff to leftarrow leftrightarrow mapsto therefore because setminus"),
        new("Giải tích", "Calculus",
            "∑∏∫∬∭∮∂∇∆∞" + "√∛∜′″‴⋯…⋮⋱" + "⌈⌉⌊⌋⟨⟩⊕⊗∝∼",
            "sum prod int iint iiint oint partial nabla increment infty " +
            "sqrt cbrt fourthroot prime dprime tprime cdots ldots vdots ddots " +
            "lceil rceil lfloor rfloor langle rangle oplus otimes propto sim"),
        new("Hy Lạp", "Greek",
            "αβγδεζηθικ" + "λμνξοπρστυ" + "φχψωΓΔΘΛΞΠ" + "ΣΥΦΨΩϵϑϖςϕ",
            "alpha beta gamma delta epsilon zeta eta theta iota kappa " +
            "lambda mu nu xi omicron pi rho sigma tau upsilon " +
            "phi chi psi omega Gamma Delta Theta Lambda Xi Pi " +
            "Sigma Upsilon Phi Psi Omega varepsilon vartheta varpi varsigma varphi"),
        new("Chỉ số", "Scripts",
            "⁰¹²³⁴⁵⁶⁷⁸⁹" + "⁺⁻⁼⁽⁾ⁿⁱᵃᵇˣ" + "₀₁₂₃₄₅₆₇₈₉" + "₊₋₌₍₎ₙᵢₐₖₓ",
            "^0 ^1 ^2 ^3 ^4 ^5 ^6 ^7 ^8 ^9 " +
            "^+ ^- ^= ^( ^) ^n ^i ^a ^b ^x " +
            "_0 _1 _2 _3 _4 _5 _6 _7 _8 _9 " +
            "_+ _- _= _( _) _n _i _a _k _x")
    ];

    public static string Shortcut(string key) => key[0] is '^' or '_' ? key : "\\" + key;

    static readonly Dictionary<string, char> replacements = BuildCommands();
    static Dictionary<string, char> BuildCommands()
    {
        var map = new Dictionary<string, char>(StringComparer.Ordinal);
        foreach (var group in Groups)
            for (int i = 0; i < group.Signs.Length; i++)
                map[Shortcut(group.Keys[i])] = group.Signs[i];
        map[@"\leq"] = '≤';
        map[@"\geq"] = '≥';
        map[@"\neq"] = '≠';
        map[@"\rightarrow"] = '→';
        return map;
    }

    public static bool Expand(TextBox box)
    {
        if (box.SelectionStart != box.SelectionEnd || box.Text is not { } text)
            return false;
        int end = box.CaretIndex;
        int start = end;
        while (start > 0 && char.IsAsciiLetter(text[start - 1]))
            start--;
        if (start > 0 && text[start - 1] == '\\')
            start--;
        else if (end >= 2 && text[end - 2] is '^' or '_')
            start = end - 2;
        else
            return false;
        if (!replacements.TryGetValue(text[start..end], out var sign))
            return false;
        box.SelectionStart = start;
        box.SelectionEnd = end;
        box.SelectedText = sign.ToString();
        return true;
    }

    public static TextBlock Symbol(string sign, string color = TextColor)
    {
        var label = Label(sign, 20, color);
        label.FontFamily = Family;
        label.TextWrapping = TextWrapping.NoWrap;
        return label;
    }

    public static Control Picker(Group current, Action<Group> choose, Action<string> insert, Action close)
    {
        var tabs = Stack(false, 2);
        foreach (var group in Groups)
        {
            var tab = Btn("", group.Title, () => choose(group));
            tab.Width = 78;
            tab.Height = 30;
            tab.Padding = new(0);
            tab.Content = Strong(group.Title, 12, group == current ? Primary : Muted);
            if (group == current)
                tab.Background = B(Highlight);
            tabs.Children.Add(tab);
        }

        var command = Strong(Shortcut(current.Keys[0]), 12, Primary);
        var example = Symbol(current.Signs[0].ToString(), Primary);
        var keys = new Avalonia.Controls.Primitives.UniformGrid { Columns = 10, Width = 398 };
        for (int i = 0; i < current.Signs.Length; i++)
        {
            string sign = current.Signs[i].ToString();
            string shortcut = Shortcut(current.Keys[i]);
            var button = Btn("", sign + "    " + shortcut + " + Tab", () => insert(sign));
            button.PointerEntered += (_, _) =>
            {
                command.Text = shortcut;
                example.Text = sign;
            };
            button.Width = 38;
            button.Height = 34;
            button.Padding = new(0);
            button.HorizontalAlignment = H.Center;
            button.Content = Symbol(sign);
            keys.Children.Add(button);
        }
        var title = Stack(false, 8, Symbol("∑", Primary), Strong(T("Ký hiệu toán học", "Math symbols")));
        var dismiss = Btn("close", T("Đóng bảng ký hiệu", "Close symbols") + "   Esc", close);
        dismiss.Height = 28;
        var hint = Row(Label(T("Gõ", "Type")), command, Label("+ Tab  →"), example);
        return PanelBox(Stack(true, 5, Ends(title, dismiss), tabs, keys,
            new Border { Height = 1, Background = B(Line) }, hint), pad: 10);
    }
}
