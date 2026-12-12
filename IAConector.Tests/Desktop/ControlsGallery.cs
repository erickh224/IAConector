using System.Collections.ObjectModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using CommunityToolkit.Mvvm.Input;
using IAConector.Desktop.Controls;
using IAConector.Desktop.Services;

namespace IAConector.Tests.Desktop;

internal static class ControlsGallery {

    public const string SampleLink = "https://t.me/mi_conector_bot?startgroup=Kq7Z2xw9&admin=manage_topics+delete_messages";

    public static Control Build() {
        var left = Column(
            Section("Marca", Logos()),
            Section("Tipografía", Typography()),
            Section("Botones", Buttons()),
            Section("Píldoras de estado", Pills()),
            Section("Mensajes en línea", Messages()),
            Section("Campos", Fields()));
        var right = Column(
            Section("Tarjeta y detalles técnicos", DetailsCard()),
            Section("Lista de chequeo", Checklist()),
            Section("Pasos", Steppers()),
            Section("Código QR", QrCards()),
            Section("Filtro y navegación", Navigation()),
            Section("Avisos y diálogos", Overlays()),
            Section("Estado vacío", new Card { Content = Empty() }));
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*"), ColumnSpacing = 32, Margin = new Thickness(32) };
        grid.Children.Add(left);
        Grid.SetColumn(right, 1);
        grid.Children.Add(right);
        return grid;
    }

    public static Geometry Icon(string key) {
        return IconResources.Find(key) ?? throw new InvalidOperationException($"Missing icon {key}");
    }

    private static StackPanel Column(params Control[] children) {
        var panel = new StackPanel { Spacing = 32 };
        panel.Children.AddRange(children);
        return panel;
    }

    private static Control Section(string title, Control content) {
        var panel = new StackPanel { Spacing = 12 };
        panel.Children.Add(Text(title, "Subtitle"));
        panel.Children.Add(content);
        return panel;
    }

    private static TextBlock Text(string text, params string[] classes) {
        var block = new TextBlock { Text = text };
        block.Classes.AddRange(classes);
        return block;
    }

    private static StackPanel Row(double spacing, params Control[] children) {
        var panel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = spacing };
        panel.Children.AddRange(children);
        return panel;
    }

    private static WrapPanel Wrap(params Control[] children) {
        var panel = new WrapPanel { ItemSpacing = 8, LineSpacing = 8 };
        panel.Children.AddRange(children);
        return panel;
    }

    private static Control Logos() {
        return Row(24,
            new AppLogo { VerticalAlignment = VerticalAlignment.Center },
            new AppMark { Width = 16, Height = 16, VerticalAlignment = VerticalAlignment.Center },
            new AppMark { Width = 24, Height = 24, VerticalAlignment = VerticalAlignment.Center },
            new AppMark { Width = 48, Height = 48, VerticalAlignment = VerticalAlignment.Center },
            new AppMark { Width = 96, Height = 96, VerticalAlignment = VerticalAlignment.Center });
    }

    private static Control Typography() {
        return Column(
            Text("Todo listo", "Display"),
            Text("Conecta tu grupo con temas", "Title"),
            Text("El bot está funcionando", "Subtitle"),
            Text("Telegram", "BodyLarge"),
            Text("Cada sesión de Claude Code tendrá su propio tema en tu grupo.", "Body"),
            Text("Carpeta de trabajo", "BodyStrong"),
            Text("El bot solo ve y abre sesiones dentro de esta carpeta.", "Caption"),
            Text("123456789:AAH-token-de-ejemplo", "Mono")).With(panel => panel.Spacing = 8);
    }

    private static Control Buttons() {
        var disabled = new Button { Content = "Continuar con tu grupo", IsEnabled = false };
        disabled.Classes.Add("primary");
        return Column(
            Wrap(
                Classed(new Button { Content = "Validar token" }, "primary"),
                new Button { Content = "Copiar enlace" }.WithIcon("Icon.Copy"),
                Classed(new Button { Content = "Abrir el log" }, "subtle").WithIcon("Icon.DocumentText"),
                Classed(new Button { Content = "Detener el bot" }, "danger"),
                Classed(new Button { Content = "Cómo instalarla" }, "link")),
            Wrap(
                disabled,
                Classed(new Button { Content = new PathIcon { Data = Icon("Icon.MoreHorizontal") } }, "icon").Named("Más acciones"),
                Classed(new Button { Content = new PathIcon { Data = Icon("Icon.Copy") } }, "icon").Named("Copiar"),
                Classed(new Button { Content = "Continuar" }, "primary").WithIcon("Icon.ChevronRight", after: true),
                Classed(new Button { Content = "Reiniciar" }, "small").WithIcon("Icon.ArrowClockwise"))).With(panel => panel.Spacing = 12);
    }

    private static Control Pills() {
        return Wrap(
            new StatusPill { Kind = StatusKind.Ok, Text = "Funcionando" },
            new StatusPill { Kind = StatusKind.Neutral, Text = "Detenido" },
            new StatusPill { Kind = StatusKind.Error, Text = "No responde" },
            new StatusPill { Kind = StatusKind.Busy, Text = "Revisando…" },
            new StatusPill { Kind = StatusKind.Warning, Text = "Pendiente" },
            new StatusPill { Kind = StatusKind.Info, Text = "Operador" });
    }

    private static Control Messages() {
        var noop = new RelayCommand(() => { });
        return Column(
            new InlineMessage { Severity = MessageSeverity.Info, Title = "Falta terminar la configuración", Message = "Te faltan el grupo y la carpeta de trabajo.", ActionText = "Continuar", ActionCommand = noop },
            new InlineMessage { Severity = MessageSeverity.Success, Message = "Grupo «Mis sesiones» listo, con temas y permisos." },
            new InlineMessage { Severity = MessageSeverity.Warning, Title = "Falta herdr", Message = "Puedes seguir, pero el bot no abrirá sesiones hasta que lo instales.", IsClosable = true },
            new InlineMessage { Severity = MessageSeverity.Error, Title = "El bot no respondió", Message = "Revisa el log y reintenta.", ActionText = "Reintentar", ActionCommand = noop }).With(panel => panel.Spacing = 8);
    }

    private static Control Fields() {
        var token = new SecretBox { Text = "123456:ABC", PlaceholderText = "Pega aquí el token", Validation = FieldValidation.Invalid, ValidationMessage = "Ese texto no parece un token: debería verse como 123456:ABC…" };
        var valid = new SecretBox { Text = "123456789:AAHdemoTokenValido", IsRevealed = true, Validation = FieldValidation.Valid, ValidationMessage = "Token validado para @mi_conector_bot" };
        return Column(
            Field("Token del bot", token),
            Field("Token revelado", valid),
            Field("Carpeta de trabajo", new FolderField { Path = "C:\\repos", ValidationMessage = "El bot solo ve y abre sesiones dentro de esta carpeta." }),
            Field("Nombre del asistente central", new TextBox { Text = "Hermes" }),
            Field("Sin valor", new TextBox { PlaceholderText = "Escribe un nombre" }),
            Row(24, new ToggleSwitch { IsChecked = true, OnContent = "Tener un asistente central", OffContent = "Tener un asistente central" }, new CheckBox { IsChecked = true, Content = "Usar otro bot" })).With(panel => panel.Spacing = 16);
    }

    private static Control Field(string label, Control input) {
        var panel = new StackPanel();
        panel.Children.Add(Text(label, "FieldLabel"));
        panel.Children.Add(input);
        return panel;
    }

    private static Control DetailsCard() {
        var actions = Classed(new Button { Content = new PathIcon { Data = Icon("Icon.MoreHorizontal") } }, "icon").Named("Más acciones");
        var open = new RelayCommand<string?>(_ => { });
        return new Card {
            Header = "Telegram",
            Description = "Conectado como @mi_conector_bot",
            Icon = Icon("Icon.Chat"),
            HeaderActions = actions,
            Content = Column(
                new StatusPill { Kind = StatusKind.Ok, Text = "Conectado" },
                new KeyValueRow { Label = "Grupo", Value = "«Mis sesiones»" },
                new KeyValueRow { Label = "Dueño", Value = "Erick (@erick)" },
                new KeyValueRow { Label = "Configuración", Value = "C:\\Users\\ana\\AppData\\Local\\IAConector\\config.json", IsMono = true, CanCopy = true, OpenCommand = open }).With(panel => panel.Spacing = 4)
        };
    }

    private static Control Checklist() {
        return new Card {
            Content = Column(
                new ChecklistItem { State = ChecklistState.Done, Text = "Bot agregado a «Mis sesiones»" },
                new ChecklistItem { State = ChecklistState.Active, Text = "Temas activados", Hint = "Activa «Temas»: nombre del grupo → Editar → Temas. Lo reviso solo." },
                new ChecklistItem { State = ChecklistState.Pending, Text = "Permiso para gestionar temas" },
                new ChecklistItem { State = ChecklistState.Optional, Text = "Permiso para eliminar mensajes" },
                new ChecklistItem { State = ChecklistState.Error, Text = "herdr", Hint = "No lo encontré en el PATH." }).With(panel => panel.Spacing = 12)
        };
    }

    public static IReadOnlyList<StepperStep> SampleSteps(int current) {
        string[] titles = ["Bot", "Tú", "Grupo", "Espacio", "Listo"];
        return titles.Select((title, index) => new StepperStep(title, index < current ? StepState.Done : index == current ? StepState.Current : StepState.Pending)).ToList();
    }

    private static Control Steppers() {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 40 };
        grid.Children.Add(new Stepper { Steps = SampleSteps(2) });
        var horizontal = new Stepper { Steps = SampleSteps(2), Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top };
        Grid.SetColumn(horizontal, 1);
        grid.Children.Add(horizontal);
        return grid;
    }

    private static Control QrCards() {
        var noop = new RelayCommand(() => { });
        return Wrap(
            new QrCard { Link = SampleLink, ExpiresAt = DateTimeOffset.Now.AddMinutes(9).AddSeconds(41), QrSize = 180, OpenCommand = noop },
            new QrCard { Link = SampleLink, State = QrCardState.Expired, QrSize = 180, RegenerateCommand = noop },
            new QrCard { Link = SampleLink, State = QrCardState.Done, QrSize = 180, DoneText = "Listo, Erick (@erick): quedaste como dueño" }).With(panel => panel.ItemSpacing = 20);
    }

    private static Control Navigation() {
        var filters = new ObservableCollection<SegmentedFilterItem> {
            new("Todas", count: 12), new("Pendientes", count: 3), new("Activas", count: 8), new("Bloqueadas", count: 1)
        };
        var pages = new ObservableCollection<NavRailItem> { new("Inicio", "Icon.Home"), new("Personas", "Icon.People") { Badge = 3 }, new("Configuración", "Icon.Settings") };
        var wide = new NavRail { ItemsSource = pages, SelectedItem = pages[0], Header = new AppLogo(), Footer = Text("IAConector Desktop 1.0.0", "Caption"), Height = 260 };
        var compact = new NavRail { ItemsSource = pages, SelectedItem = pages[1], IsCompact = true, Header = new AppMark { Width = 28, Height = 28 }, Height = 260 };
        var rails = Row(16, wide, compact);
        return Column(new SegmentedFilter { ItemsSource = filters, SelectedItem = filters[1] }, rails).With(panel => panel.Spacing = 16);
    }

    private static Control Overlays() {
        var dialog = new ConfirmDialog { Title = "¿Detienes el bot?", Message = "Deja de responder en Telegram hasta que lo inicies de nuevo.", ConfirmText = "Detener el bot", IsDestructive = true, Width = 440, HorizontalAlignment = HorizontalAlignment.Left };
        return Column(
            Row(12, new Toast { Text = "Enlace copiado" }, new Toast { Text = "No pude copiar", Severity = MessageSeverity.Error }),
            Row(16, new ProgressRing(), new ProgressRing { Width = 32, Height = 32, Thickness = 3 }, Text("Iniciando el bot…", "Body", "Secondary")),
            dialog).With(panel => panel.Spacing = 16);
    }

    private static Control Empty() {
        return new EmptyState {
            Icon = Icon("Icon.People"),
            Title = "No hay solicitudes pendientes",
            Text = "Cuando alguien le escriba al bot por primera vez, aparecerá aquí.",
            ActionText = "Ver todas",
            ActionCommand = new RelayCommand(() => { })
        };
    }

    private static T Classed<T>(T control, params string[] classes) where T : StyledElement {
        control.Classes.AddRange(classes);
        return control;
    }

    private static Button Named(this Button button, string name) {
        Avalonia.Automation.AutomationProperties.SetName(button, name);
        ToolTip.SetTip(button, name);
        return button;
    }

    private static Button WithIcon(this Button button, string key, bool after = false) {
        ButtonAssist.SetIcon(button, Icon(key));
        ButtonAssist.SetIconAfter(button, after);
        return button;
    }

    private static T With<T>(this T control, Action<T> configure) {
        configure(control);
        return control;
    }
}
