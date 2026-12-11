# DeskLoaf for Windows

*English | [Türkçe](#türkçe)*

A C# + WPF adaptation of DeskLoaf for Windows 10 and Windows 11. Built on the architecture of the original macOS project [freakme83/deskloaf](https://github.com/freakme83/deskloaf) (`SpriteLibrary`, `PetPlayer`, `BehaviorScheduler`, `PetSession`, `PetPreferences`), it compiles in one click using the built-in .NET Framework 4.x compiler (`csc.exe`) with no external SDK or Python installation required.

## Features

- **Click-Through & Interactive Mode:** Click-through (`WS_EX_TRANSPARENT`) by default; unlock from the system tray to drag the pet, click for reactions, or right-click directly on the pet.
- **Window Surface & Mouse Follow:** Detects active window top edges to walk across open windows, or optionally follows the mouse cursor.
- **Pomodoro Timer & Speech Bubbles:** Built-in 25/5 and 50/10 minute focus/break timers with pixel-style speech bubbles.
- **Battery Saver & Synthesized Audio:** Automatically curls up to sleep when battery drops to 20% or below; includes toggleable in-memory WAV sound effects (no external audio files needed).
- **Multi-Monitor, Multi-Pet & Hotkey:** Display selection, running multiple pets simultaneously, loading custom `runtime.json` characters, Windows startup toggle, and `Ctrl+Alt+D` global hide/show shortcut.

## Setup & Build

> **Note:** Per [LICENSE-ASSETS.md](https://github.com/freakme83/deskloaf/blob/main/LICENSE-ASSETS.md), Yoko's demo sprite assets are not included in this package.

### 1. Inside the original `deskloaf` repository (PR / subfolder)

Place this folder inside the `deskloaf` repository (e.g. `windows\`). `build.bat` will automatically build from `..\characters\yoko\m1` (and apply M3.1 clips if Python + Pillow is available):

```bat
run.bat
```

### 2. Standalone or with a custom character

Place your character's `runtime.json` and `sheets\` folder under `.\runtime\`, or set `DESKLOAF_RUNTIME_DIR`:

```bat
set DESKLOAF_RUNTIME_DIR=C:\path\to\character_runtime
call build.bat
.build\DeskLoaf.exe
```

## License & Attribution

- Source code is licensed under the [MIT License](LICENSE) (`Copyright (c) 2026 DeskLoaf contributors`).
- Original project: [https://github.com/freakme83/deskloaf](https://github.com/freakme83/deskloaf)
- Yoko demo visual assets are covered by a separate license: [LICENSE-ASSETS.md](https://github.com/freakme83/deskloaf/blob/main/LICENSE-ASSETS.md)

---

## Türkçe

DeskLoaf'ın Windows 10 ve Windows 11 için C# + WPF uyarlamasıdır. Orijinal macOS projesi [freakme83/deskloaf](https://github.com/freakme83/deskloaf) mimarisini (`SpriteLibrary`, `PetPlayer`, `BehaviorScheduler`, `PetSession`, `PetPreferences`) temel alır ve harici SDK veya ek kurulum gerektirmeden Windows ile yerleşik gelen .NET Framework 4.x derleyicisi (`csc.exe`) ile tek tıkla derlenir.

### Özellikler

- **Tıklama Geçiren / Etkileşimli Mod:** Varsayılan olarak tıklama geçirir (`WS_EX_TRANSPARENT`); sistem tepsisinden kilidi açtığınızda sürükleyip taşıyabilir, tıklayarak tepki alabilir veya doğrudan üzerine sağ tıklayabilirsiniz.
- **Pencere Üstünde Yürüme ve Fare Takibi:** Açık pencerelerin üst kenarını algılayarak pencere tepelerinde yürüyebilir veya fare imlecini takip edebilir.
- **Pomodoro Zamanlayıcı & Konuşma Balonları:** 25/5 ve 50/10 dk odak/mola zamanlayıcısı ve piksel konuşma balonları içerir.
- **Pil Koruma ve Ses Efektleri:** Pil %20 veya altına düştüğünde otomatik uyku moduna geçer; harici ses dosyası gerektirmeyen kapatılabilir WAV efektleri sunar.
- **Çoklu Monitör, Çoklu Karakter ve Kısayol:** Monitör seçimi, aynı anda birden fazla karakter çalıştırma, özel `runtime.json` yükleme, Windows başlangıcında çalıştırma ve `Ctrl+Alt+D` ile anında gizle/göster desteği sunar.

### Kurulum ve Derleme

> **Not:** [LICENSE-ASSETS.md](https://github.com/freakme83/deskloaf/blob/main/LICENSE-ASSETS.md) gereği Yoko demo görselleri bu pakete dahil edilmemiştir.

1. **Orijinal `deskloaf` reposu içinde (PR / Alt Klasör):** Bu klasörü `deskloaf` reposunun içine (ör. `windows\`) koyup `run.bat` dosyasını çalıştırın; `build.bat` otomatik olarak `..\characters\yoko\m1` üzerinden derler.
2. **Bağımsız kullanım veya özel karakter ile:** Karakterinizin `runtime.json` ve `sheets\` klasörünü `.\runtime\` altına koyun veya `DESKLOAF_RUNTIME_DIR` ortam değişkenini ayarlayıp `build.bat` çalıştırın.

### Lisans ve Atıf

- Kaynak kod [MIT Lisansı](LICENSE) ile lisanslanmıştır (`Copyright (c) 2026 DeskLoaf contributors`).
- Orijinal proje: [https://github.com/freakme83/deskloaf](https://github.com/freakme83/deskloaf)
- Yoko demo görselleri ayrı lisansa tabidir: [LICENSE-ASSETS.md](https://github.com/freakme83/deskloaf/blob/main/LICENSE-ASSETS.md)
