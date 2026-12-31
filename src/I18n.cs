using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Windows.Forms;

namespace UniLoad
{
    public static class I18n
    {
        public static bool English { get; private set; }
        public static CultureInfo Culture { get { return CultureInfo.GetCultureInfo(English ? "en-US" : "tr-TR"); } }
        public static CultureInfo CsvCulture { get { return CultureInfo.GetCultureInfo("tr-TR"); } }
        private sealed class Key { public string Text; }
        private static readonly ConditionalWeakTable<Control, Key> keys = new ConditionalWeakTable<Control, Key>();
        public static readonly object Dynamic = new object();
        private static readonly Dictionary<string, string> words = new Dictionary<string, string> {
            {"Baud hızı 115200 olmalı.", "Baud rate must be 115200."},
            {"Adım Süresi", "Step Duration"},
            {"Klasik","Classic"},{"Batarya","Battery"},{"Liste","List"},{"Liste Testi","List Test"},{"Listeyi Düzenle","Edit List"},
            {"Klasik Testler", "Classical Tests"}, {"Batarya Testi", "Battery Test"}, {"Sabit Yükleme", "Constant Load"}, {"Yükleme Testi", "Loading Test"},
            {"Gerilim Kesimi", "Voltage Cutoff"}, {"Süre Kesimi", "Time Cutoff"}, {"Kesme Gerilimi", "Cutoff Voltage"}, {"Kesme Süresi", "Cutoff Time"},
            {"Deşarj Akımı", "Discharge Current"}, {"Akım Adımı", "Current Step"}, {"Hedef Akım", "Target Current"}, {"Yük Gerilimi", "Load Voltage"},
            {"Yük Direnci", "Load Resistance"}, {"Yük Gücü", "Load Power"}, {"Yük Akımı", "Load Current"}, {"Yük Modu", "Load Mode"},
            {"TEST AYARLARI", "TEST SETTINGS"}, {"TEST SÜRESİ", "TEST TIME"}, {"GRAFİK", "GRAPH"}, {"GERİLİM", "VOLTAGE"}, {"AKIM", "CURRENT"}, {"GÜÇ", "POWER"},
            {"DİRENÇ", "RESISTANCE"}, {"KAPASİTE", "CAPACITY"}, {"SÜRE", "TIME"}, {"Gerilim", "Voltage"}, {"Akım", "Current"}, {"Güç", "Power"},
            {"Direnç", "Resistance"}, {"Kapasite", "Capacity"}, {"Süre", "Time"}, {"Zaman", "Time"}, {"Yok", "None"}, {"Kanal", "Channel"},
            {"Otomatik Bağlan", "Auto Connect"}, {"Bağlantı Kes", "Disconnect"}, {"Bağlanmadı", "Disconnected"}, {"Bağlandı", "Connected"}, {"Bağlan", "Connect"},
            {"Data Kaydet", "Save Data"}, {"Başlat", "Start"}, {"Durdur", "Stop"}, {"İptal", "Cancel"}, {"Izgara", "Grid"}, {"Noktalar", "Markers"},
            {"Çizgi", "Line"}, {"Az Kalın", "Medium Thin"}, {"İnce", "Thin"}, {"Orta", "Medium"}, {"Kalın", "Thick"},
            {"Haberleşme Günlüğü", "Communication Log"}, {"Temizle", "Clear"}, {"Olaylar", "Events"}, {"Ham Veri", "Raw Data"}, {"Takip", "Follow"}, {"Ölçüm", "Measurement"},
            {"Hata Anında Dur", "Pause on Error"}, {"Devam Et", "Resume"}, {"Excel Dosyası", "Excel File"},
            {"Ölçüm kaydını .xlsx olarak kaydedin.", "Save measurement data as .xlsx."},
            {"Ölçeği: Otomatik", "Scale: Automatic"}, {"Sıfırla", "Reset"}, {"Kaydet", "Save"}, {"Otomatik", "Automatic"},
            {"Hedef akıma ulaşıldı", "Target current reached"}, {"Kullanıcı durdurdu", "Stopped by user"}, {"Kesme gerilimi", "Voltage cutoff"}, {"Süre sınırı", "Time limit"},
            {"Güç sınırı aşıldı", "Power limit exceeded"},
            {"Test hatası", "Test error"}, {"Tamamlandı", "Completed"}, {"Çalışıyor", "Running"}, {"Hazır", "Ready"}, {"Seri:", "Serial:"},
            {"Veriler Kaydedildi", "Data Saved"}, {"Veri Kaydı", "Data Recording"}, {"Veri Kaydedilemedi", "Cannot Save Data"},
            {"Ölçüm Verilerini Kaydet", "Save Measurement Data"}, {"Grafiği kaydet", "Save Graph"}, {"Grafik kaydedilemedi", "Cannot Save Graph"},
            {"PNG görüntüsü", "PNG Image"}, {"JPEG görüntüsü", "JPEG Image"}, {"Kaydedilecek Veri Yok", "No Data to Save"},
            {"Bağlantı hatası", "Connection error"}, {"Port listeleme hatası", "Port enumeration error"}, {"Kullanılabilir COM port yok.", "No COM ports available."},
            {"Bağlan veya Otomatik Bağlan düğmesini kullanın.", "Use Connect or Auto Connect."}, {"COM portlar aranıyor", "Searching COM ports"},
            {"cihaz kimliği sorgulanıyor", "reading device identity"}, {"bağlanılıyor", "connecting"}, {"Bağlantı kesildi", "Disconnected"},
            {"Cihaz bağlantısı kayboldu. Kabloyu kontrol edin.", "Device connection lost. Check the cable."}, {"İşlem iptal ediliyor", "Cancelling"},
            {"Önce uygun cihaza bağlanın.", "Connect to a supported device first."}, {"Bu kanaldaki test henüz tamamlanmadı.", "This channel's test has not finished yet."},
            {"OFF doğrulanamadı", "OFF not confirmed"}, {"Yükün kapandığı doğrulanamadı", "Load OFF could not be confirmed"},
            {"Referans okunamadı", "Cannot read reference"}, {"referansı doğrulanamadı", "reference could not be verified"}, {"modu doğrulanamadı", "mode could not be verified"},
            {"Akım ölçümü referansa oturmadı", "Measured current did not settle at the reference"}, {"istenen", "requested"}, {"okunan", "readback"}, {"hedef", "target"}, {"ölçüm", "measurement"},
            {"Test", "Test"}, {"Sol Y ekseni · mavi eğri", "Left Y axis · blue series"}, {"Sağ Y ekseni · turuncu eğri. Yok seçilirse kapanır.", "Right Y axis · orange series. Select None to hide."},
            {"Bağlantı kapatma bilgisi", "Disconnect Details"}, {"Web sitesi açılamadı", "Cannot open website"}, {"Koyu Tema", "Dark Theme"}, {"Dil", "Language"},
            {"dk", "min"}, {"Koyu", "Dark"}, {"Açık", "Light"}, {"testi başlatıldı:", "test started:"}, {"Kullanıcı otomatik bağlantı başlattı:", "User started auto-connect:"},
            {"Arama tamamlandı:", "Search completed:"}, {"bulunamadı", "not found"}, {"baud hızında desteklenen cihaz", "baud supported device"},
            {"Port kapatma bilgisi", "Port close details"}, {"Haberleşme denetimi", "Communication check"}, {"Port denetimi", "Port check"},
            {"kapatıldı", "closed"}, {"bağlantı kayboldu", "connection lost"}, {"Bağlantı / arama iptal edildi.", "Connection / search cancelled."},
            {"Bağlantı kesildi.", "Disconnected."}, {"Arama iptal edildi.", "Search cancelled."}, {"Cihaz veya COM port seçimi", "Device or COM port selection"},
            {"Baud hızı", "Baud rate"}, {"Test türü", "Test type"},
            {"Başlangıç gerilimi okunamadı.", "Cannot read initial voltage."}, {"Geçerli gerilim/akım/güç ölçümü alınamadı.", "Cannot read valid voltage/current/power measurements."},
            {"Akım, adım, kesme gerilimi ve süre değerlerini kontrol edin.", "Check the current, step, cutoff voltage and time values."},
            {"UTL8212+ için akım kanal başına en fazla 20 A olabilir.", "UTL8212+ current is limited to 20 A per channel."},
            {"Yük direnci 0,05–7500 Ω olmalı.", "Load resistance must be 0.05–7500 Ω."},
            {"UTL8212+ için güç kanal başına en fazla 200 W olabilir.", "UTL8212+ power is limited to 200 W per channel."},
            {"UTL8211+ için güç en fazla 400 W olabilir.", "UTL8211+ power is limited to 400 W."},
            {"Önce çalışan testleri durdurun.","Stop the running tests first."}, {"Cihaz bağlantısı kapalı.", "Device connection is closed."},
            {"Test hazırlığı yapılmadı.", "Test preparation has not completed."}, {"Cihaz kimlik yanıtı boş.", "Device identity response is empty."},
            {"Cihazın kimlik yanıtı tanınmadı:", "Unrecognized device identity response:"}, {"Desteklenmeyen model:", "Unsupported model:"},
            {"Desteklenmeyen üretici:", "Unsupported manufacturer:"}, {"Ölçüm değeri sayıya çevrilemedi:", "Cannot parse measurement:"},
            {"Bağlantı kurulamadı", "Connection failed"}, {"Web sitesi açılamadı:", "Cannot open website:"}
        };
        private static readonly KeyValuePair<string, string>[] replacements = words.OrderByDescending(p => p.Key.Length).ToArray();
        public static void SetLanguage(bool english)
        {
            English = english; Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo(english ? "en-US" : "tr-TR");
            Thread.CurrentThread.CurrentUICulture = Thread.CurrentThread.CurrentCulture;
        }
        public static string Text(string value)
        {
            if (!English || String.IsNullOrEmpty(value)) return value;
            string exact; if (words.TryGetValue(value, out exact)) return exact;
            foreach (KeyValuePair<string, string> word in replacements) if (word.Key.Length > 2) value = value.Replace(word.Key, word.Value);
            return value;
        }
        public static void Apply(Control control)
        {
            // The journal is data, not a UI caption; assigning Text clears it.
            if (control is TrafficLog) return;
            FlexibleNumericUpDown numeric = control as FlexibleNumericUpDown; if (numeric != null) numeric.RefreshNumberFormat();
            if (!(control is ComboBox) && !(control is NumericUpDown) && !(control is TextBoxBase) && control.Tag != Dynamic && !String.IsNullOrEmpty(control.Text))
            {
                Key key = keys.GetValue(control, c => new Key { Text = c.Text }); control.Text = Text(key.Text);
            }
            foreach (Control child in control.Controls) Apply(child);
        }
    }
}
