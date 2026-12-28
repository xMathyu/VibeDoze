using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using VibeDoze.Core;

namespace VibeDoze.UI;

/// <summary>
/// Translates the fixed texts written in the XAML (Spanish) to the interface language. Each window calls
/// <see cref="Localize"/> after InitializeComponent and again when <see cref="Loc.Changed"/> fires. Texts the code
/// sets at runtime come already translated (<see cref="Loc.T"/>) and are left alone: only the XAML ones are here.
/// </summary>
internal static class Localizer
{
    /// <summary>XAML text (Spanish, whitespace collapsed) → English.</summary>
    private static readonly Dictionary<string, string> English = new(StringComparer.Ordinal)
    {
        // Panel
        ["Cancelar"] = "Cancel",
        ["Activar VibeDoze"] = "Turn on VibeDoze",
        ["Reanudar ahora"] = "Resume now",
        ["Tapa cerrada"] = "Lid closed",
        ["Mantener activa"] = "Keep active",
        ["Sesiones"] = "Sessions",
        ["No hay agentes abiertos. Funciona con VS Code, Cursor, JetBrains y cualquier terminal."] =
            "No agents open. Works with VS Code, Cursor, JetBrains and any terminal.",
        ["Mantener activa durante"] = "Keep active for",
        ["Sin"] = "No limit",
        ["Pantalla encendida"] = "Screen on",
        ["Protección térmica"] = "Thermal protection",
        ["Protección de batería"] = "Battery protection",
        ["Batería baja"] = "Low battery",
        ["Salir de VibeDoze"] = "Quit VibeDoze",
        ["Suspender"] = "Sleep",
        ["Ajustes"] = "Settings",

        // Settings: sidebar and General
        ["Ajustes de VibeDoze"] = "VibeDoze Settings",
        ["Agentes"] = "Agents",
        ["Tapa y energía"] = "Lid & power",
        ["Protección"] = "Protection",
        ["Actualizaciones"] = "Updates",
        ["Cómo arranca VibeDoze y cómo te avisa."] = "How VibeDoze starts and how it lets you know.",
        ["VibeDoze activado"] = "VibeDoze on",
        ["Apágalo para pausarlo sin cerrarlo: no mantiene despierta la laptop ni toca la tapa."] =
            "Turn it off to pause it without quitting: it won't keep the laptop awake or touch the lid.",
        ["Iniciar con Windows"] = "Start with Windows",
        ["Arranca en la bandeja al iniciar sesión."] = "Starts in the system tray when you sign in.",
        ["Notificaciones"] = "Notifications",
        ["Avisos de temperatura, batería, límite de tiempo y actualizaciones."] =
            "Temperature, battery, time limit and update alerts.",
        ["Idioma"] = "Language",
        ["Por defecto, el idioma de Windows."] = "By default, the Windows display language.",
        ["Diagnóstico"] = "Diagnostics",
        ["Al cerrar la tapa, ahora"] = "Closing the lid, right now",
        ["La acción que Windows aplica en este momento."] = "What Windows does at this moment.",
        ["Abrir"] = "Open",
        ["Registro de actividad"] = "Activity log",
        ["Ajustes avanzados"] = "Advanced settings",
        ["settings.json: umbral de CPU, otros agentes, repositorio de actualizaciones."] =
            "settings.json: CPU threshold, other agents, update repository.",

        // Settings: Agents
        ["Elige qué agentes mantienen despierta la laptop."] = "Choose which agents keep the laptop awake.",
        ["Vigilar Claude Code"] = "Watch Claude Code",
        ["Vigilar Codex"] = "Watch Codex",
        ["Vigilar otros agentes"] = "Watch other agents",
        ["Otros agentes"] = "Other agents",
        ["Detección precisa (hooks)"] = "Precise detection (hooks)",
        ["Hooks de Claude Code"] = "Claude Code hooks",
        ["Hooks de Codex"] = "Codex hooks",
        ["Sin hooks, VibeDoze detecta el trabajo por uso de CPU, salvo en la extensión de Codex, que necesita hooks. Con hooks sabe exactamente cuándo empieza y termina cada respuesta."] =
            "Without hooks, VibeDoze detects work by CPU use, except for the Codex extension, which needs hooks. With hooks it knows exactly when each response starts and ends.",
        ["Vigilar Paperclip"] = "Watch Paperclip",
        ["Para los agentes de un Paperclip que corre en esta laptop, también dentro de WSL o Docker. VibeDoze le pregunta cuáles están trabajando."] =
            "For the agents of a Paperclip running on this laptop, inside WSL or Docker too. VibeDoze asks it which ones are working.",
        ["Agentes en un servidor (SSH)"] = "Agents on a server (SSH)",
        ["Agentes en un servidor por SSH"] = "Agents on a server over SSH",
        ["Recibir sus hooks por SSH"] = "Receive their hooks over SSH",
        ["Para Claude Code o Codex instalados en otra máquina (una instancia EC2, un servidor) a la que entras por SSH desde esta laptop, en la terminal o con VS Code Remote-SSH."] =
            "For Claude Code or Codex installed on another machine (an EC2 instance, a server) that you reach over SSH from this laptop, in the terminal or with VS Code Remote-SSH.",
        ["Copiar"] = "Copy",
        ["1. El túnel, en tu ~/.ssh/config"] = "1. The tunnel, in your ~/.ssh/config",
        ["Agrega esta línea bajo el Host del servidor y vuelve a conectarte."] =
            "Add this line under the server's Host and connect again.",
        ["2. Los hooks, en el servidor"] = "2. The hooks, on the server",
        ["Con esa conexión abierta, pega este comando en el servidor. Instala los hooks de Claude Code, y los de Codex si está."] =
            "With that connection open, paste this command on the server. It installs the Claude Code hooks, and the Codex ones if Codex is there.",
        ["Estado"] = "Status",

        // Settings: Lid and power
        ["Qué pasa mientras los agentes trabajan y cuando terminan."] = "What happens while agents work and when they finish.",
        ["Seguir trabajando con la tapa cerrada"] = "Keep working with the lid closed",
        ["Mientras un agente trabaja, cerrar la tapa no suspende la laptop. Cuando termina, se suspende sola."] =
            "While an agent works, closing the lid doesn't put the laptop to sleep. When it finishes, the laptop sleeps on its own.",
        ["Luz Slash con la tapa cerrada"] = "Slash light with the lid closed",
        ["Probar"] = "Try it",
        ["Con la tapa cerrada, la barra muestra el estado: una luz la recorre mientras un agente trabaja, parpadea si necesita tu respuesta y respira al terminar."] =
            "With the lid closed, the bar shows the status: a light runs along it while an agent works, it blinks when it needs your answer and it breathes when done.",
        ["Apagada mientras usas la laptop"] = "Off while you use the laptop",
        ["La barra solo se enciende con la tapa cerrada. Desactívalo para ver tu animación de Armoury Crate."] =
            "The bar only lights up with the lid closed. Turn this off to see your Armoury Crate animation.",
        ["Al terminar con la tapa cerrada"] = "When done with the lid closed",
        ["En Modern Standby, suspender tarda ~1 min; si no entra, hiberna."] =
            "On Modern Standby, sleep takes ~1 min; if it doesn't start, it hibernates.",
        ["Margen después de terminar"] = "Grace period after finishing",
        ["Tiempo para leer la respuesta antes de soltar la laptop."] = "Time to read the response before letting the laptop go.",
        ["Mantener la pantalla encendida"] = "Keep the screen on",
        ["Solo con la tapa abierta, mientras un agente trabaja."] = "Only with the lid open, while an agent works.",

        // Settings: Keep active
        ["La laptop sigue despierta el tiempo que elijas, como con Caffeine."] =
            "The laptop stays awake for as long as you choose, like Caffeine.",
        ["Desactívalo para que la pantalla se apague según tu ajuste de Windows y la laptop siga despierta, por ejemplo para usar Claude desde el teléfono. Teams puede verte Ausente."] =
            "Turn it off to let the screen turn off as set in Windows while the laptop stays awake, for example to use Claude from your phone. Teams may show you as Away.",
        ["Desactivar"] = "Turn off",
        ["Sin límite"] = "No limit",
        ["Iniciar"] = "Start",
        ["Minutos personalizados"] = "Custom minutes",
        ["Personalizado"] = "Custom",
        ["Tras un minuto sin teclado ni mouse pulsa F15, una tecla que ninguna app usa. Sigue con la tapa cerrada: no se suspende, Teams te ve Disponible y un monitor externo queda encendido. Sin la pantalla encendida no pulsa F15: solo evita que se suspenda. Con un tiempo elegido dura eso aunque Claude termine antes; sin límite, se desactiva cuando Claude termina. Al desactivarse, la laptop vuelve a suspenderse como siempre. Si se suspende antes, también se desactiva."] =
            "After a minute without keyboard or mouse it presses F15, a key no app uses. It keeps going with the lid closed: the laptop doesn't sleep, Teams sees you as Available and an external monitor stays on. Without the screen on it doesn't press F15: it only keeps the laptop from sleeping. With a set time it lasts that long even if Claude finishes earlier; with no limit, it turns off when Claude finishes. Once it's off, the laptop sleeps as usual again. If the laptop sleeps before that, it turns off too.",

        // Settings: Protection
        ["Para que no se recaliente ni se quede sin batería dentro de una funda."] =
            "So it doesn't overheat or run out of battery inside a bag.",
        ["Temperatura"] = "Temperature",
        ["Temperatura límite"] = "Temperature limit",
        ["Entonces"] = "Then",
        ["Solo con batería"] = "Only on battery",
        ["Enchufada es normal que se caliente (cargando, jugando con agentes corriendo)."] =
            "Plugged in, running hot is normal (charging, gaming, agents running).",
        ["Batería"] = "Battery",
        ["Deja de mantenerla despierta y, si la tapa está cerrada, la suspende."] =
            "Stops keeping it awake and, if the lid is closed, puts it to sleep.",

        // Settings: Updates
        ["Las versiones nuevas llegan desde GitHub Releases."] = "New versions come from GitHub Releases.",
        ["Actualizar automáticamente"] = "Update automatically",
        ["Descarga en segundo plano, verifica el SHA-256 e instala cuando ningún agente esté trabajando."] =
            "Downloads in the background, checks the SHA-256 and installs when no agent is working.",
    };

    /// <summary>What a property showed in the XAML (the source text) and what we put there last.</summary>
    private sealed record Shown(string Source, string Text);

    private static readonly ConditionalWeakTable<DependencyObject, Dictionary<DependencyProperty, Shown>> Seen = new();

    /// <summary>Relabels every fixed text under <paramref name="root"/> (the logical tree: hidden sections too).</summary>
    public static void Localize(DependencyObject root) => Walk(root);

    private static void Walk(DependencyObject node)
    {
        switch (node)
        {
            case Window window:
                Translate(window, Window.TitleProperty);
                break;
            case TextBlock text:
                Translate(text, TextBlock.TextProperty);
                break;
            case ContentControl control when control.Content is string:
                Translate(control, ContentControl.ContentProperty);
                break;
        }
        if (node is FrameworkElement { ToolTip: string }) Translate(node, FrameworkElement.ToolTipProperty);
        Translate(node, AutomationProperties.NameProperty);

        if (node is TextBlock) return; // its children are the runs of its own Text
        foreach (var child in LogicalTreeHelper.GetChildren(node))
            if (child is DependencyObject d) Walk(d);
    }

    private static void Translate(DependencyObject target, DependencyProperty property)
    {
        if (BindingOperations.IsDataBound(target, property)) return;
        if (target.GetValue(property) is not string current || current.Length == 0) return;

        var shown = Seen.GetOrCreateValue(target);
        // The XAML text, unless the code replaced what we put there since (then that text is the source).
        string source = shown.TryGetValue(property, out var last) && last.Text == current ? last.Source : current;
        if (!English.TryGetValue(Key(source), out var english))
        {
            shown.Remove(property); // set by the code at runtime: not ours
            return;
        }
        string text = Loc.En ? english : source;
        shown[property] = new Shown(source, text);
        if (text != current) target.SetValue(property, text);
    }

    private static string Key(string text) => string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}
