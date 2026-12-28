VibeDoze keeps your laptop awake while Claude Code, Codex or your Paperclip agents are working, even with the lid closed, and puts it to sleep when they finish. It also includes *Keep active* (screen on and Teams showing Available) and thermal and battery protection.

### What's new

- **Clearer switch in Keep active.** *With the screen off*, added in 1.10.0, is now **Screen on** and works the way you'd expect: on, the screen stays on; off, it turns off as set in Windows while the laptop stays awake for the time you choose. If you had already changed it, your choice is kept.
- You'll find it in the panel, under the durations, and in *Settings → Keep active*. Turn it off to leave the laptop available to Claude from your phone, for example with `claude remote-control`. Choose a duration rather than *No limit*, which ends when Claude finishes its first task.
- With it off, VibeDoze doesn't press F15, so Teams may show you as Away. Battery and thermal protection still apply.

### Install

1. Download **VibeDoze.exe** from *Assets*. It's a single executable; you don't need to install .NET.
2. Save it anywhere (for example, `%LOCALAPPDATA%\Programs\VibeDoze`) and open it.
3. Windows SmartScreen may warn you because the executable isn't signed. Choose *More info → Run anyway*.
4. Open **Settings** from the panel. In *General*, turn on **Start with Windows** and, in *Agents → Precise detection (hooks)*, press **Turn on** for Claude Code and Codex. In Codex, approve the hooks once with `/hooks`.

If you already have VibeDoze, it updates itself when no agent is working.

Requirements: Windows 10/11 x64.

---

### Novedades

- **Interruptor más claro en Mantener activa.** *Con la pantalla apagada*, que llegó en la 1.10.0, ahora es **Pantalla encendida** y funciona como se espera: activado, la pantalla queda encendida; desactivado, se apaga según tu ajuste de Windows y la laptop sigue despierta el tiempo que elijas. Si ya lo habías cambiado, se respeta tu elección.
- Está en el panel, debajo de los tiempos, y en *Ajustes → Mantener activa*. Desactívalo para dejar la laptop disponible para Claude desde el teléfono, por ejemplo con `claude remote-control`. Elige un tiempo en vez de *Sin límite*, que termina cuando Claude acaba su primera tarea.
- Desactivado, VibeDoze no pulsa F15, así que Teams puede verte Ausente. Las protecciones térmica y de batería siguen activas.

### Instalación

1. Descarga **VibeDoze.exe** desde *Assets*. Es un único ejecutable que no necesita instalar .NET.
2. Guárdalo donde quieras (por ejemplo, `%LOCALAPPDATA%\Programs\VibeDoze`) y ábrelo.
3. Windows SmartScreen puede advertir porque el ejecutable no está firmado. Elige *Más información → Ejecutar de todas formas*.
4. Abre **Ajustes** desde el panel. En *General* activa **Iniciar con Windows** y, en *Agentes → Detección precisa (hooks)*, pulsa **Activar** para Claude Code y Codex. En Codex, aprueba los hooks una vez con `/hooks`.

Si ya tienes VibeDoze, se actualiza solo cuando no hay agentes trabajando.

Requisitos: Windows 10/11 x64.
