# KalaVRAM

**Give your Windows apps room on the GPU while keeping your local model a click away.**

KalaVRAM watches apps you choose. When one opens, it can unload **one selected LM Studio model**. After the last watched app closes, KalaVRAM waits eight seconds and loads that model again. You can also use the manual controls. It starts in monitor mode every time.

[![Blender stays open as free GPU memory increases from 5,326 to 7,697 MiB](KalaVRAM-demo-preview.gif)](https://github.com/KalayantraStudio/KalaVRAM/raw/refs/heads/main/KalaVRAM-Blender-demo-v3.mp4)

[Watch the 29-second demo (MP4, 5.6 MB)](https://github.com/KalayantraStudio/KalaVRAM/raw/refs/heads/main/KalaVRAM-Blender-demo-v3.mp4) · [Get the free Windows build](https://github.com/KalayantraStudio/KalaVRAM/releases/tag/v0.2.0)

With the same Blender viewport open, unloading an idle Qwen3.5 2B model freed **2,371 MiB (2.32 GiB)** on an RTX 4060 Laptop GPU. Each figure is the median of seven readings. The video condenses the 24.3-second restore after Blender closed. The setup sequence uses an example app list. Use an idle model because unloading can interrupt active requests.

<details>
<summary>Desktop dashboard with sample readings</summary>

![KalaVRAM desktop dashboard with simulated readings and a demo model](dashboard.png)

</details>

### Who it's for

Say you keep a local coding assistant loaded between requests, then open Blender and a video editor. Both apps need the same GPU. Select both in KalaVRAM and the model stays out of the way until both close. If you only need a timeout, [LM Studio’s built-in idle timer](https://lmstudio.ai/docs/developer/core/ttl-and-auto-evict) may be enough.

In a separate test, unloading a 2B model freed **2.31 GiB** while Blender stayed open. Your result depends on model size, GPU offload and context length. [See the measurements and method](benchmark.md).

### Requirements

- Windows 10 or 11, x64, with .NET Framework 4.8.
- For model control, run [LM Studio](https://lmstudio.ai/) with its [local CLI](https://lmstudio.ai/docs/cli) at `%USERPROFILE%\.lmstudio\bin\lms.exe`. Load a local model first. No API server or API key is needed.
- The memory gauge reads the first NVIDIA GPU reported by `nvidia-smi`. Process detection works without the gauge.

**Version 0.2 controls LM Studio only.** The watch list can include other Windows apps. Adding one makes it a trigger. KalaVRAM does not close those apps, empty their caches or manage models in Ollama, ComfyUI or other runtimes.

### Try it

1. Extract the Windows release archive and run `KalaVRAM-0.2.exe`, or build from source below. This prototype is unsigned. Windows may show a warning. Review the source if you prefer to build it yourself.
2. Click **Choose apps**, search for an app and check it. Repeat for any others and click **Save watch list**. If an app is missing, browse for its executable or use **Add by name**. Common suggestions may not be installed.
3. Open a watched app and check that it shows **Running**. Matching uses the process filename. For launchers choose the process that stays open. Blender shortcuts are mapped to `blender.exe`.
4. In LM Studio, load a model that is safe to interrupt. Click **Refresh** in KalaVRAM and select that instance. Try **Release now** and **Restore now** before enabling **Start automatic mode**.
5. Keep KalaVRAM open or minimised. A watched app that is already open also triggers release. Reopening an app during the cooldown cancels the countdown.

> **Active jobs can be interrupted.** Use an idle model that no other client needs. KalaVRAM cannot tell whether another application depends on it. Another client can also reload a model while a watched app is open. Do not rely on automatic mode to reserve VRAM.

<details>
<summary>See the app picker with sample entries</summary>

![Checked Blender entry alongside sample running and installed apps](picker.png)

</details>

### Restore and privacy

The app checks for watched processes about every 2.5 seconds. Restoring may take longer than the cooldown. It requests the saved model key or path, instance ID and context length when available. LM Studio may apply its defaults for other options, including GPU offload. If you pause after release, restore manually. On a failed command or interrupted session, check LM Studio first and use **Restore now** if needed.

The app reads local process names, Start menu shortcuts and registered application paths. Its watch list and pending restore information live in `%LOCALAPPDATA%\KalaVRAM`. That information can include a model path or identifier. KalaVRAM has no analytics or remote service. No models or third-party applications are bundled.

### Build and test

In PowerShell, from the extracted source folder, run

```powershell
.\build.ps1 -Test
```

The script uses the Windows .NET Framework compiler and writes `build\KalaVRAM-0.2.exe`. Omit `-Test` for an app-only build. Close the executable before recompiling. The automated suite uses two temporary test processes and a simulated model CLI. It never unloads a real model. The optional `build\Checks.exe --read-only` checks local discovery, GPU telemetry and the LM Studio model count.

### Feedback

Bug reports are welcome. Include your Windows and LM Studio versions, the steps to reproduce, and what happened. Use fictional model names. Remove personal information, prompts, filenames and local paths from screenshots.

### License

Copyright 2026 KalaVRAM contributors. Distributed under the [GNU General Public License version 3 only](LICENSE), without warranty. LM Studio and the other applications mentioned are independent products.
