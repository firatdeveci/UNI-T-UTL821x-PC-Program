# UNI-T UTL821x+ PC Program V1.1

**[English](#english) | [Türkçe](#türkçe)**

![Loading test](docs/loading-test.png)

## English

Windows control program for the UNI-T UTL8211+ (single channel) and UTL8212+ (dual channel) DC electronic loads.

- **Tests:** constant load (CC, CV, CR, CP), stepped loading test, battery discharge and 1–16 step list test
- **Dual channel:** CH1 and CH2 can run different tests at the same time
- **Live view:** graph with selectable axes, gauges, capacity (Ah) and communication log
- **Export:** measurements to Excel (.xlsx), graphs to PNG/JPEG
- **Interface:** Turkish/English, light/dark theme
- **Demo mode:** try it without a device

**Run:** open `bin\UniLoad.exe` (requires .NET Framework 4.8). Select a COM port or a demo model, then press Connect. The device must be set to 115200 baud.

**User guide:** [Illustrated user guide (PDF)](docs/USER-GUIDE.pdf) – step-by-step instructions with annotated screenshots

**Limits:** UTL8211+ 40 A / 400 W; UTL8212+ 20 A / 200 W per channel. A running test stops and the load turns off if the measured power exceeds the limit.

**Build:** `powershell -ExecutionPolicy Bypass -File .\build.ps1`

> The test functions were verified with demo and simulated devices, not on a physical load. Use at your own risk.

## Türkçe

UNI-T UTL8211+ (tek kanal) ve UTL8212+ (çift kanal) DC elektronik yükler için Windows kontrol programı.

- **Testler:** sabit yükleme (CC, CV, CR, CP), kademeli yükleme, batarya deşarj ve 1–16 adımlı liste testi
- **Çift kanal:** CH1 ve CH2 aynı anda farklı testler çalıştırabilir
- **Canlı izleme:** eksenleri seçilebilen grafik, göstergeler, kapasite (Ah) ve haberleşme günlüğü
- **Dışa aktarma:** ölçümler Excel (.xlsx), grafikler PNG/JPEG
- **Arayüz:** Türkçe/İngilizce, açık/koyu tema
- **Demo modu:** cihaz olmadan denenebilir

**Çalıştırma:** `bin\UniLoad.exe` dosyasını açın (.NET Framework 4.8 gerekir). COM portunu veya demo modelini seçip Bağlan'a basın. Cihazın baud hızı 115200 olmalıdır.

**Kullanım kılavuzu:** [Resimli kullanım kılavuzu (PDF)](docs/KULLANICI-KILAVUZU.pdf) – oklu ekran görüntüleriyle adım adım anlatım

**Sınırlar:** UTL8211+ 40 A / 400 W; UTL8212+ kanal başına 20 A / 200 W. Ölçülen güç sınırı aşarsa test durur ve yük kapatılır.

**Derleme:** `powershell -ExecutionPolicy Bypass -File .\build.ps1`

Teknik ayrıntılar: [docs/KULLANIM.md](docs/KULLANIM.md)

> Test işlevleri fiziksel yükte değil, demo ve benzetilmiş cihazlarla doğrulandı. Kullanım sorumluluğu size aittir.

## Screenshots / Ekran görüntüleri

Demo mode / Demo modu

| Dark theme / Koyu tema | Battery test / Batarya testi |
|---|---|
| ![Dark theme](docs/dark-theme.png) | ![Battery test](docs/battery-test.png) |

---

Fırat Deveci · [firatdeveci.com](https://www.firatdeveci.com)
