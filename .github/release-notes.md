VibeDoze keeps your laptop awake while Claude Code, Codex or your Paperclip agents are working, even with the lid closed, and puts it to sleep when they finish. It also includes *Keep active* (screen on and Teams showing Available) and thermal and battery protection.

### What's new

- **Paperclip agents.** VibeDoze can now keep the laptop awake while the agents of a [Paperclip](https://github.com/paperclipai/paperclip) running on it are working, inside WSL or Docker too. Turn on **Watch Paperclip** in *Settings → Agents → Paperclip*, press **Connect** and approve the access once in the browser. It's off by default.
- Each working agent shows up in the panel as *Paperclip · CEO*, with the name of its company. If an agent is waiting for your answer, or its task is queued, the laptop can sleep.
- VibeDoze only connects to Paperclip on this laptop (`127.0.0.1`). Paperclip has no read-only keys, so VibeDoze's key acts as your user, without instance admin rights. It's stored encrypted, and **Disconnect** revokes it.
- If Paperclip runs in WSL, it needs its `authenticated` mode: in `local_trusted` it refuses connections from Windows.

### Install

1. Download **VibeDoze.exe** from *Assets*. It's a single executable; you don't need to install .NET.
2. Save it anywhere (for example, `%LOCALAPPDATA%\Programs\VibeDoze`) and open it.
3. Windows SmartScreen may warn you because the executable isn't signed. Choose *More info → Run anyway*.
4. Open **Settings** from the panel. In *General*, turn on **Start with Windows** and, in *Agents → Precise detection (hooks)*, press **Turn on** for Claude Code and Codex. In Codex, approve the hooks once with `/hooks`.

If you already have VibeDoze, it updates itself when no agent is working.

Requirements: Windows 10/11 x64.

---

### Novedades

- **Agentes de Paperclip.** VibeDoze ya puede mantener despierta la laptop mientras trabajan los agentes de un [Paperclip](https://github.com/paperclipai/paperclip) que corre en ella, también dentro de WSL o Docker. Activa **Vigilar Paperclip** en *Ajustes → Agentes → Paperclip*, pulsa **Conectar** y aprueba el acceso una vez en el navegador. Viene desactivado.
- Cada agente que trabaja aparece en el panel como *Paperclip · CEO*, con el nombre de su empresa. Si un agente espera tu respuesta o su tarea está en cola, la laptop puede dormir.
- VibeDoze solo se conecta al Paperclip de esta laptop (`127.0.0.1`). Paperclip no tiene claves de solo lectura, así que la de VibeDoze actúa con tu usuario, sin permisos de administrador de la instancia. Se guarda cifrada y **Desconectar** la revoca.
- Si Paperclip corre en WSL, necesita su modo `authenticated`: en `local_trusted` rechaza las conexiones desde Windows.

### Instalación

1. Descarga **VibeDoze.exe** desde *Assets*. Es un único ejecutable que no necesita instalar .NET.
2. Guárdalo donde quieras (por ejemplo, `%LOCALAPPDATA%\Programs\VibeDoze`) y ábrelo.
3. Windows SmartScreen puede advertir porque el ejecutable no está firmado. Elige *Más información → Ejecutar de todas formas*.
4. Abre **Ajustes** desde el panel. En *General* activa **Iniciar con Windows** y, en *Agentes → Detección precisa (hooks)*, pulsa **Activar** para Claude Code y Codex. En Codex, aprueba los hooks una vez con `/hooks`.

Si ya tienes VibeDoze, se actualiza solo cuando no hay agentes trabajando.

Requisitos: Windows 10/11 x64.
