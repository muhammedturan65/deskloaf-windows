# DeskLoaf for Windows

DeskLoaf'ın Windows 10 ve Windows 11 için C# + WPF uyarlamasıdır. Orijinal macOS projesi olan [freakme83/deskloaf](https://github.com/freakme83/deskloaf) mimarisini (`SpriteLibrary`, `PetPlayer`, `BehaviorScheduler`, `PetSession`, `PetPreferences`) temel alır ve harici SDK veya ek kurulum gerektirmeden Windows ile yerleşik gelen .NET Framework 4.x derleyicisi (`csc.exe`) ile derlenir.

## Özellikler

- **Tıklama Geçiren / Etkileşimli Mod:** Varsayılan olarak tıklama geçirir (`WS_EX_TRANSPARENT`); sistem tepsisinden kilidi açtığınızda sürükleyip taşıyabilir, tıklayarak tepki alabilir veya doğrudan üzerine sağ tıklayabilirsiniz.
- **Pencere Üstünde Yürüme ve Fare Takibi:** Açık pencerelerin üst kenarını algılayarak pencere tepelerinde yürüyebilir veya fare imlecini takip edebilir.
- **Pomodoro Zamanlayıcı & Konuşma Balonları:** 25/5 ve 50/10 dk odak/mola zamanlayıcısı ve piksel konuşma balonları içerir.
- **Pil Koruma ve Ses Efektleri:** Pil %20'nin altına düştüğünde otomatik uyku moduna geçer; harici `.wav` dosyası gerektirmeyen kapatılabilir ses efektleri sunar.
- **Çoklu Monitör, Çoklu Karakter ve Kısayol:** Monitör seçimi, aynı anda birden fazla karakter çalıştırma, özel `runtime.json` yükleme, Windows başlangıcında çalıştırma ve `Ctrl+Alt+D` ile anında gizle/göster desteği sunar.

## Kurulum ve Derleme

> **Not:** [LICENSE-ASSETS.md](https://github.com/freakme83/deskloaf/blob/main/LICENSE-ASSETS.md) gereği Yoko demo görselleri bu pakete dahil edilmemiştir.

### 1. Orijinal `deskloaf` reposu içinde (PR / Alt Klasör)

Bu klasörü `deskloaf` reposunun içine (ör. `windows\`) koyduğunuzda `build.bat` otomatik olarak `..\characters\yoko\m1` üzerinden derler (Python + Pillow kuruluysa M3.1 kliplerini de otomatik ekler):

```bat
run.bat
```

### 2. Bağımsız kullanım veya özel karakter ile

Yoko veya kendi karakterinizin `runtime.json` ve `sheets\` dosyalarını `.\runtime\` klasörüne koyun ya da `DESKLOAF_RUNTIME_DIR` ortam değişkeniyle gösterin:

```bat
set DESKLOAF_RUNTIME_DIR=C:\yol\karakter_runtime
call build.bat
.build\DeskLoaf.exe
```

## Lisans ve Atıf

- Kaynak kod [MIT Lisansı](LICENSE) ile lisanslanmıştır (`Copyright (c) 2026 DeskLoaf contributors`).
- Orijinal proje: [https://github.com/freakme83/deskloaf](https://github.com/freakme83/deskloaf)
- Yoko demo görselleri ayrı lisansa tabidir: [LICENSE-ASSETS.md](https://github.com/freakme83/deskloaf/blob/main/LICENSE-ASSETS.md)
