namespace DockBuddy.Server;

/// <summary>A setting a widget offers in the PC layout editor. Shown as a text box, or a drop-down when Choices is set.</summary>
public record WidgetOption(string Key, string Label, string Default, string[]? Choices = null, Func<string[]>? LiveChoices = null);

/// <summary>
/// Describes one kind of built-in phone widget: its name in the editor, where it sits by default, and
/// what can be configured. The drawing and behaviour live on the phone (a DeckWidget subclass registered
/// in WidgetRegistry.java under the same Kind).
/// </summary>
/// <param name="Kind">Id shared with the phone, e.g. "clock".</param>
/// <param name="Title">Name shown in the PC editor.</param>
/// <param name="Col">Default position (cell column, 0-6), row (0-3) and size in cells.</param>
/// <param name="DefaultColor">#RRGGBB, or null if the widget has no color setting.</param>
/// <param name="ColorLabel">What the color is called in the editor (e.g. "Color del control").</param>
/// <param name="DefaultVisible">False = it starts removed from the screen; add it from a free cell in the editor.</param>
/// <param name="Options">Extra settings shown when the widget is clicked in the editor.</param>
public record WidgetDef(
    string Kind, string Title, int Col, int Row, int W = 1, int H = 1,
    string? DefaultColor = null, bool DefaultVisible = true, WidgetOption[]? Options = null,
    string ColorLabel = "Color")
{
    public DeckWidget CreateDefault() => new()
    {
        Kind = Kind, Col = Col, Row = Row, W = W, H = H, Visible = DefaultVisible
    };
}

/// <summary>
/// All widget kinds. To add a custom widget: (1) add a line below, (2) add a DeckWidget subclass on the
/// phone and register it in WidgetRegistry.java with the same kind. Order = priority when two widgets'
/// default cells collide (the later one starts hidden). See docs/WIDGETS.md.
/// </summary>
public static class WidgetRegistry
{
    /// <summary>Shown in the editor for "whatever Windows is using"; stored as an empty value.</summary>
    public const string DefaultDevice = "(Predeterminada de Windows)";

    private static string[] DeviceChoices()
    {
        var names = new List<string> { DefaultDevice };
        if (OperatingSystem.IsWindows())
            try { names.AddRange(new Audio.WindowsAudioOutputs().Devices()); }
            catch (Exception ex) { Console.Error.WriteLine(ex); }
        return names.ToArray();
    }

    // One tile per playback device (phone side: OutputWidget.java). Several kinds, because a page holds one tile of each kind.
    private static WidgetDef Output(int n, int col, int row, string color) => new(
        "output" + n, "Salida de audio " + n, col, row, W: 3, H: 2, DefaultColor: color, DefaultVisible: false,
        ColorLabel: "Color de la salida", Options: new[]
        {
            new WidgetOption("device", "Salida", "", LiveChoices: DeviceChoices),
            new WidgetOption("title", "T\u00edtulo (vac\u00edo = autom\u00e1tico)", ""),
        });

    private static readonly List<WidgetDef> Defs = new()
    {
        new("volume", "Volumen", Col: 0, Row: 0, H: 2, DefaultColor: "#1E88E5", ColorLabel: "Color del control"),
        new("mute", "Silenciar", Col: 0, Row: 2, DefaultColor: "#37474F"),
        new("menu", "Ajustes", Col: 0, Row: 3, DefaultColor: "#263238"),
        new("stats", "Monitor del sistema", Col: 6, Row: 0, H: 2, DefaultColor: "#1B2630", ColorLabel: "Color de fondo"),
        new("mascot", "Mascota", Col: 6, Row: 2, DefaultColor: "#26A69A"),
        new("page", "Cambio de página", Col: 6, Row: 3, DefaultColor: "#37474F"),

        // Previous / play-pause / next in one tile (a row when wider than tall, stacked otherwise).
        new("media", "Controles multimedia", Col: 1, Row: 3, W: 3, DefaultColor: "#37474F", DefaultVisible: false),

        // Microphone mute (phone side: MicWidget.java).
        new("mic", "Silenciar micrófono", Col: 1, Row: 3, DefaultColor: "#37474F", DefaultVisible: false),

        // Per-application volume faders (phone side: MixerWidget.java). Best at 3+ cells wide.
        new("mixer", "Mezclador de audio", Col: 1, Row: 2, W: 3, H: 2, DefaultColor: "#1E88E5", DefaultVisible: false, ColorLabel: "Color del control"),

        // Example of a custom widget with options (phone side: ClockWidget.java).
        new("clock", "Reloj", Col: 1, Row: 0, W: 2, DefaultColor: "#1B2630", ColorLabel: "Color de fondo", DefaultVisible: false, Options: new[]
        {
            new WidgetOption("format", "Horas", "24h", new[] { "24h", "12h" }),
            new WidgetOption("seconds", "Segundos", "off", new[] { "off", "on" }),
        }),

        Output(1, 0, 0, "#22D3EE"),
        Output(2, 3, 0, "#A78BFA"),
        Output(3, 0, 2, "#F472B6"),
        Output(4, 3, 2, "#4ADE80"),
        Output(5, 0, 0, "#FBBF24"),
        Output(6, 3, 0, "#F87171"),
    };

    public static IReadOnlyList<WidgetDef> All => Defs;

    public static WidgetDef? Find(string kind) => Defs.FirstOrDefault(d => d.Kind == kind);
}
