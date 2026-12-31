# UNI-T UTL821x Pc Program V1.1

## Liste Testi

Her kanal için 1–16 adım, tek yük modu (CC, CV, CR veya CP), tekrar sayısı veya sürekli çalışma seçilebilir.
Her adımın hedefi, süresi ve kesme gerilimi ayrıdır. 0 V o adımın gerilim kesimini devre dışı bırakır.
Liste başında her modda yüksek akım aralığı (CURR:RANGE MAX) seçilir. Ölçüm aralığı 250 ms olarak planlanır.
Yükleme veya liste testi başladığında grafik o kanala geçer. CH1/CH2 anahtarı yalnızca grafiği değiştirir.

C# / Windows Forms, .NET Framework 4.8. UTL8211+ / UTL8212+ ve iki demo modeli.
Harici NuGet paketi gerekmez. Çalıştırmak için `Baslat.cmd` veya `bin\UniLoad.exe` açılır.

## Bağlantı ve görünüm

Açılışta bağlantı denenmez. Port listesi kendiliğinden güncellenir; fiziksel port yoksa
`---` görünür. Listeden gerçek port veya UTL8211+ Demo / UTL8212+ Demo seçilip Bağlan'a basılır.
Otomatik Bağlan yalnızca tıklanınca gerçek portlarda arama yapar; demo seçiliyken pasiftir.
Bağlıyken yalnızca Bağlantı Kes etkindir. Baud seçimi kaldırılmıştır; bağlantı daima
115200 baud, 8N1 ve akış kontrolü olmadan yapılır. API'ye başka bir hız verilirse port
açılmaz ve IDN gönderilmez. Bağlantı yokken veya cihaz tanınmadığında durum çubuğunda
kırmızı **Baud hızı 115200 olmalı.** uyarısı görünür; başarılı bağlantıda uyarı kalkar.
Kimlik yalnızca bağlantıda IDN ile doğrulanır; periyodik IDN sorgusu yoktur.

Başlık çubuğunda pencere düğmelerinin yanında açık/koyu tema anahtarı ve **TR / EN** dil
seçimi vardır. Anahtarda simge yerine **Açık / Koyu** (İngilizcede Light / Dark) yazılır.
Tema tıklanarak veya yatay sürüklenerek değiştirilir. Dil arayüzü, test
ayarlarını, grafik eksenlerini ve menüleri anında değiştirir. Son cihaz/COM seçimi,
tema ve dil `%LOCALAPPDATA%\FiratDeveci\UniLoad\preferences.ini` içinde saklanır. Açılışta
cihaz, tema ve dil seçimleri geri gelir; eski kayıtlı baud değeri kullanılmaz.
Bağlantı yine yalnızca kullanıcı düğmesine basınca kurulur.

Bağlantı ve kanal durumları tek satırda yan yanadır. Üretici/DC elektronik yük metinleri
durum çubuğundan kaldırılmıştır; model, seri, sürüm ve bağlantı bilgisi korunur.
Kanalın Çalışıyor/Kullanıcı Durdurdu/Hazır gibi durum metinleri durum çubuğunda gösterilmez;
test olayları haberleşme günlüğünde kalır. Koyu temada kilitli seçenekler ve sayısal
alanlar okunaklı kalır. Başlık düğmeleri çizimle oluşturulur; küçültme, büyütme ve geri
yüklemede yerel başlık parçalarının araya girmesi önlenir.

Bağlan yeşil, Bağlantı Kes kırmızı, Otomatik Bağlan mavi, etkin İptal kehribar rengindedir.
Kullanıcının gönderdiği LogoNoTrans.png, assets/logo.png olarak gömülür; tıklanınca firatdeveci.com açılır.
Yanındaki **Data Kaydet** düğmesi tüm ölçüm verilerini Excel (.xlsx) olarak dışa aktarır.
Tek kanalda CH1, çift kanalda CH1 ve CH2 sayfaları bulunur. Durum çubuğunun
sağındaki ☰ düğmesi haberleşme panelini açar/kapatır. Uzun TX/RX yanıtları panel
sınırında alt satıra geçer; veri kesilmez, yatay kaydırma gerekmez. Günlük temizlenebilir.
Normal Bağlan işleminde İptal etkinleştirilmez; kısa bağlantılarda yanıp sönmez.
İptal yalnızca Otomatik Bağlan araması sırasında etkindir. Üst boşluk azaltılmıştır.

Günlükte varsayılan **Olaylar** görünümü ölçümü zaman, kanal, referans ve ayrı V/A/W/ohm
alanlarıyla gösterir. **Ham veri** görünümü tam TX/RX konuşmasını açar. **Takip** kapatılarak
kayıt akarken ekranın kayması durdurulabilir. Filtre değiştirmek ham veri tamponunu silmez.
**Hata Anında Dur** isteğe bağlıdır. Seçildiğinde hata satırı günlüğe eklenir ve
günlükte yeni satır eklenmesi durur; cihaz haberleşmesi, testler ve ölçüm veri kaydı
bu seçenek tarafından durdurulmaz. **Devam Et** ile o andan itibaren günlük tekrar
akar. Duraklama sırasındaki haberleşme günlüğe sonradan eklenmez. Seçeneği kaldırmak
veya Temizle'ye basmak da günlüğü devam ettirir. Dil/tema değiştirmek hata bağlamını
silmez. Takip seçeneği yalnızca otomatik kaydırmayı, Hata Anında Dur günlük eklemeyi yönetir.

## Çift Kanal Görünümü

Kanal sayısı bağlantıdaki cihaz kimliğine göre belirlenir. UTL8212+ / UTL8212+ Demo'da
CH1 ve CH2 test ayarları aynı anda, üst üste görünür. Her bloğun değerleri ve Başlat/Durdur
düğmeleri kendi kanalına aittir. Grafiğin kanal seçimi test ayarlarını, testleri veya canlı
ölçüm alanlarını değiştirmez; yalnızca grafikte gösterilen veri kanalını seçer.

Alt bölümde kanal başına bir sayısal ölçüm satırı vardır: GERİLİM - CH1, AKIM - CH1 vb.
ve GERİLİM - CH2, AKIM - CH2 vb. Gerilim, akım, güç, direnç, kapasite ve süre iki kanal için
aynı anda gösterilir. Tek kanallı cihazda ikinci ayar bloğu ve ikinci ölçüm satırı gizlenir.

Üstteki Klasik Testler / Batarya Testi / Liste Testi seçimi boşta olan kanalların editörünü değiştirir;
çalışan kanalın türünü değiştirmez. Böylece CH1 yükleme yaparken CH2 batarya testi yürütebilir.
Sağ panel kaydırılmaz. Pencere sağ alt köşedeki çizgili tutamaktan (24 × 24 piksel) veya kenarlardan
sürüklenerek boyutlandırılır; ekranı kaplayan pencerede tutamak görünmez. Yükseklik yetmediğinde analog
göstergeler gizlenir, pencere büyüyünce geri gelir. Test ayarları ve alttaki sayısal ölçümler her boyutta
kalır. Program 1100 × 728 piksel boyutunda açılır ve cihaz bağlanınca boyutunu değiştirmez. Göstergeler
tek kanalda yaklaşık 602, çift kanalda yaklaşık 970 piksel yükseklikten sonra görünür. En küçük pencere
tek kanalda 1100 × 600, çift kanalda 1100 × 728 pikseldir. Test olayları haberleşme günlüğündedir.

Değer girilebilen kutular ve açılır listeler, fare üzerine gelince mavi zemin ve mavi kenarlık alır. Yazmak için
tıklanan sayı kutusunun kenarlığı mavi kalır. Gri zeminli kutular kilitlidir (bağlantı yok, test çalışıyor veya
seçili test türü o değeri kullanmıyor); fareyle üzerlerine gelince renk değişmez.

## Klasik testler

**Sabit Yükleme:** CC (akım/A), CV (gerilim/V), CR (direnç/Ω) veya CP (güç/W) seçilebilir.
En yüksek akım UTL8211+ için 40 A, UTL8212+ için kanal başına 20 A'dır; UTL8212+
bağlanınca daha yüksek girilmiş akım ayarları 20 A'ya iner.
CC testlerinde giriş kapalıyken hedef akıma uygun kademe seçilir. UTL8211+ için 4 A'ya,
Liste dışındaki testlerde UTL8212+ için kanal başına 2 A'ya kadar MIN; üstündeki hedeflerde MAX kullanılır.
Bu seçim sabit CC, yükleme ve batarya CC testlerinde yapılır; test ortasında kademe değişmez.
Örneğin daha önce düşük kademede kalmış bir UTL8211+ üzerinde 5 A hedefiyle test başlatmak
CURR:RANGE MAX gönderir. Referans geri okuma ve OFF doğrulaması korunur.
Yük Modu kutusunun genişliği diğer sayısal ayar kutularıyla aynıdır; sağda birim alanı kadar boşluk korunur.
Seçilen mod ve referans cihazdan geri okunup doğrulanır. Değer doğru değilse yük açılmaz.
Gerilim kesme değerine düşünce veya Durdur'a basılınca biter. Süre sınırı veya kademeli
artış uygulanmaz. Grafik sıfırlanır ve çizilmez; canlı göstergeler ve veri kaydı devam eder.
CR 0,05–7500 Ω aralığındadır. CP UTL8211+ için en fazla 400 W, UTL8212+ için kanal başına
en fazla 200 W'tır. Cihaz tarafından reddedilen veya sınırlanan bir değerin
geri okuması eşleşmezse test durur.

**Güç sınırı:** Klasik, batarya ve liste testlerinde cihazın ölçtüğü güç UTL8211+ için 400 W'ı,
UTL8212+ için kanal başına 200 W'ı aşarsa test durur ve o kanalın yükü kapatılır; diğer kanal
çalışmaya devam eder. Günlükte `Güç sınırı aşıldı: 228,00 W > 200 W` gibi bir satır görünür.
CP modunda, tam sınırda ölçüm dalgalanması testi kesmesin diye %2 pay vardır (408 W / 204 W).
Denetim ölçüm geldikçe yapılır; ani aşımlara karşı cihazın kendi korumasının yerini tutmaz.

CC ve CV ayarları üç; CR ve CP ayarları iki ondalık basamakla işlenip gönderilir.
Örneğin CR'de `1.234` girişi `1.23` olarak uygulanır. Geri okuma karşılaştırması seçilen
modun basamak sayısına göre yapılır. Bütün sayısal kutular hem `12,34` hem `12.34` girişini
12 tam 34 yüzde bir olarak kabul eder; ayırıcılar binlik gruplama olarak yorumlanmaz.

**Yükleme testi:** akım 0.000 A'dan başlar, seçilen Akım Adımı ile Hedef Akıma yükselir.
Yükleme testinde Kesme Gerilimi **0 V** ise gerilim kesimi devre dışıdır; başlangıçta
veya test sırasında gerilim 0 V olsa da akım adımları hedefe doğru sürer.
Pozitif kesme gerilimi seçildiğinde gerilim kesimi uygulanır.
X/Y1/Y2 yalnızca cihazın gerilim, akım, güç, direnç ve süre verilerini kullanır.
Akım referansı, referans gücü ve ayrı ölçülen güç seçenekleri kaldırılmıştır.
Güç cihazın yanıtından alınır; gerilim × ayar akımı olarak yeniden hesaplanmaz.
Her yeni akım ayarı geri okunur, ardından cihazın gerçek ölçüm paketi alınır.
Önceki adıma ait veya geçici olarak başka adımı gösteren akım yanıtında aynı ayar
korunur ve 10 ms aralıkla tekrar okunur. Ortalama alınmaz; grafiğe cihazın tek bir
gerçek ölçüm paketi yazılır. Kabul bandı, gerçekleşen akım artışının %45'i
(en az 1 mA) kadardır; komşu tam adımın ölçümü bu banda girmez. 1,5 saniyede ilgili
adım okunamazsa test hata ile durur ve yük kapatılır; sonraki akım ayarı gönderilmez.
Zaman aşımı/bozuk ölçüm yanıtı üç kez denenir. Gerilim kesimi ve kullanıcı Durdur
işlemi tekrar okuma sırasında da geçerlidir. Seçilen adım süresi alt sınırdır;
gerçek ölçüm gecikirse adım da gecikir. Veri ya da grafik değeri uydurulmaz.
Akım Adımı ve Hedef Akım en az 0,010 A (10 mA) olmalıdır. Arayüz ve test denetleyicisi
bu sınırı uygular. Başlangıçtaki 0 A noktası yük girişi kapalıyken ölçülür. İlk pozitif
referans gönderilip geri okunduktan sonra giriş açılır; örneğin 0,100 A adımında giriş
0 A referansıyla açılmaz. Sonraki referanslar aynı adım sırasını izler; her geçerli ölçüm
grafiğe eklenir. Sabit yükleme ve batarya sınırları
bu değişiklikten etkilenmez.
Örneğin hedef 1 A ve adım 0.1 A ise 0.0, 0.1, 0.2, ... 1.0 A uygulanır. Hedef adımın tam
katı değilse son adım doğrudan hedefe tamamlanır; hedef aşılmaz. Hedef akımda veya
kesme geriliminde test biter ve yük kapatılır.

Her yeni referans şu sırayı izler:

1. CC akım referansı CURR komutuyla gönderilir.
2. CURR? ile programlanmış referans geri okunur. Fark 0.0005 A'dan büyükse test durur.
3. Referans doğrulandıktan sonra ölçümün yenilenmesi için varsayılan 100 ms beklenir;
   100 ms altındaki yükleme adımlarında seçilen adım süresi kullanılır (en az 50 ms).
4. MEAS:REAL? ile gerçek gerilim, akım, güç ve direnç alınır.
5. Akımın bu adıma ait gerçek ölçümü okununca tüm paket bir kez grafiğe eklenir.
   Eski/komşu adıma ait yanıt aynı akım ayarında tekrar okunur. Okuma tamamlanmadan
   sonraki akım ayarı gönderilmez. Gerilim kesiminde son gerçek ölçümle test biter.
   Kalıcı okuma hatasında veya akım adımı 1,5 saniyede ölçülemezse yük kapatılır.

**Adım Süresi** her kanal için ayrı ayarlanır: varsayılan 50 ms, aralık 50–50.000 ms.
Bu değer bir referanstan sonraki referansa geçmeden önce geçmesi gereken en az süredir.
Referans bir kez gönderilir; uzun adım boyunca 100 ms döngüsünde canlı ölçüm, kapasite,
Veri kaydı ve kesme gerilimi denetimi devam eder. Ara ölçümler yükleme eğrisine tekrar eklenmez.
Son hedefe ulaşıldığında test biter; son hedefte ayrıca adım süresi kadar beklenmez.

Kılavuzdaki 100 µs–50 s dahili dinamik mod süresi, RS232 üzerinden bu uygulamanın
komut/geri okuma döngüsüyle aynı değildir. 50 ms alt ve 50.000 ms üst sınırları yazılım
tercihleridir; gerçek adım cihazın yanıt süresi nedeniyle daha uzun sürebilir. Kaynak:
https://www.rcscomponents.kiev.ua/datasheets/UTL8212_.pdf

Seçilen süre 100 ms veya fazlaysa doğrulanmış referans sonrası ölçümden önce 100 ms;
daha kısaysa seçilen süre kadar beklenir. Seri haberleşme ve gerekiyorsa
ölçüm okuma süresi buna eklenir. Yanıt yavaşsa adım daha uzun sürer. Gecikmeyi kapatmak için
peş peşe hızlı referanslar gönderilmez. Zaman damgaları gerçek ölçüm zamanıdır.
Windows/RS232 üzerinden tam 100 ms gerçek zaman garantisi verilmez.

## Batarya testi

- **Gerilim kesimi:** seçilen deşarj akımında, kesme gerilimine kadar çalışır. Süre alanı pasiftir.
- **Süre kesimi:** seçilen deşarj akımında, Kesme süresi kadar çalışır. Gerilim alanı pasiftir.
- Kapasite, ölçülen akımın zamana göre integraliyle Ah olarak hesaplanır.
- Kapasite hesabı klasik testlerde de yapılır; sayaç her yeni testte sıfırlanır.
- Süre bitiminde bekleyen ölçüm sorgusu iptal edilir ve yük kapatılır.
- Başlat / Durdur ve ayarlar her kanalın kendi bloğundadır.

Batarya testleri uygulamanın CC ölçüm döngüsüyle yürütülür; cihazın dahili BAT programına
geçilmez. Kesim ve kapasite hesabını uygulama yapar.

## Test başlatma ve durdurma

Bu sürümde aynı test denetleyicisi **gerçek cihaz ve demo cihazı** için kullanılır.
Başlat'a basılınca ilgili kanalın yükü önce kapatılır ve OFF doğrulanır; ardından seçilen mod
ayarlanıp geri okunur. Gerilim kesimi kullanılan testte başlangıç gerilimi zaten kesme
değerinin altındaysa yük açılmaz. İlk referans doğrulandıktan sonra ON durumu geri okunur.

Durdur, hedefe ulaşma, kesme, hata, bağlantı kesme ve pencereyi kapatma akışlarında
uygulamanın yönettiği kanala INP 0 gönderilir ve INP? ile OFF doğrulanır. Doğrulanamayan
kapatma ayrıca hata olarak gösterilir. Çift kanalda komut grupları seri kilitle yürür ve her ölçümde kanal tekrar seçilir;
iki kanalın komutları karışmaz. Bekleme sırasında diğer kanal ilerleyebilir.

Yükleme ve batarya testi bitince eğri korunur. Boşta alınan 0 A ölçümleri test eğrisine eklenmez; dijital/analog
göstergeler ise mevcut canlı ölçümü göstermeye devam eder. Yeni testte o kanalın eğrisi ve
kapasitesi temizlenir. Yeni bağlantıda bütün eğriler temizlenir.
**Test Süresi** bağlantıyla ilerlemez: ilk Başlat'a kadar sıfırdır, ilgili kanalın testiyle
başlar ve test bitince son değerde kalır. Boşta ölçümler bu süreyi değiştirmez.

## Demo

Listeden demo modeli seçip Bağlan'a basın. Demo fiziksel COM portu oluşturmaz; aynı CC/CV/CR/CP,
referans geri okuma, ON/OFF ve ölçüm komutlarını bellekte işler. Başlık ve durum DEMO'dur.
Klasik sabit yükleme, kademeli yükleme ve iki batarya kesim seçeneği demoda da çalışır.
UTL8212+ Demo'da CH1 ve CH2 farklı testleri aynı anda çalıştırabilir.

Demo bataryaları hızlı deneme için CH1'de 0.02 Ah, CH2'de 0.03 Ah kapasiteyle modellenir.
Bunlar arayüz/test simülasyonudur; gerçek cihaz veya batarya ölçümü olarak değerlendirilmez.

## Grafik ve göstergeler

Klasik testlerde varsayılan **X: Akım [A], Y1: Gerilim [V], Y2: Yok**.
Eksenler zaman, gerilim, akım, güç veya direnç olarak değiştirilebilir. Y1 mavi, Y2 turuncu;
otomatik X ve Y eksenleri pozitif ölçümlerde sıfırdan başlar. Batarya seçildiğinde X otomatik olarak Zaman, Y1 Gerilim olur;
klasik testlere dönüldüğünde Akım/Gerilim seçimi geri gelir. Y2 seçimi korunur.
Başlat'a basılmadan hiçbir eksen seçiminde grafik verisi birikmez. Boşta okumalar yalnızca
göstergeleri yeniler. Test türü değiştirildiğinde boşta olan kanalın eski eğrisi temizlenir.

- Noktaya 5 piksel yaklaşınca X/Y değerleri görünür.
- X/Y1/Y2 etiketleri ve nokta bilgisi gerçek cihaz ölçümlerini gösterir.
  Ek referans eksenleri veya hesaplanmış güç serileri yoktur.
- Elle ayarda tüm ölçüm türleri için X/Y sınırları 0,1 hassasiyettedir. Fare tekerleğinin
  her çentiği X aralığını 0,1; Ctrl+tekerlek Y1/Y2 üst sınırlarını 0,1 değiştirir.
  Tutamaç sürükleme ve sağ tuşla taşıma da 0,1 adımlara oturur.
- Yükleme testinde otomatik akım ekseni hedef akıma göre baştan belirlenir. Örneğin
  1,22 A hedefte veri 1,05 A'dan 1,21 A'ya ilerlerken eski noktalar yeniden ölçeklenmez.
  Elle ayarlanan sınırlar önceliklidir; Sıfırla hedefe göre otomatik aralığa döner.
  Ölçüm planlanan aralığı aşarsa gerçek veriyi kesmemek için aralık genişletilir.
- Tekerlek X yakınlaştırır; Ctrl+tekerlek Y ölçeğini sıfır tabanını koruyarak değiştirir.
- Sağ tık Sıfırla görünümü geri alır; Kaydet PNG/JPEG üretir.
- Sağ tuşa basılı tutup sürüklemek X ve Y görünümünü birlikte taşır. Sürükleme menüyü açmaz;
  kısa sağ tık menüyü açmaya devam eder. Taşınmış görünümde Y alt sınırı da hareket eder;
  Sıfırla otomatik ölçeğe ve sıfır Y başlangıcına döndürür.
- Y1 ve Y2'nin üst ucundaki tutamaç veya üst değer yazısı yukarı/aşağı sürüklenebilir.
  Ayarlanan eksenin üst sınırı sabit kalır; diğer eksen otomatik ölçeklenmeye devam eder.
  Dolu tutamaç sabit, boş tutamaç otomatik ölçeği gösterir. İki eksen de sıfırdan başlar.
- Üst uca çift tıklamak veya sağ tıktaki ilgili Y Otomatik seçeneği sadece o ekseni otomatiğe
  döndürür. Sıfırla her iki ekseni de otomatiğe alır. Yeni örnekler sabit üst sınırı değiştirmez;
  eksenin ölçüm türü değiştirilince o eksen otomatiğe döner.
- X ekseninin sol ve sağ uçlarındaki tutamaçlar yatay sürüklenerek alt/üst sınır ayarlanır.
  Sınırlar yeni veri geldiğinde sabit kalır. X tutamacına çift tık veya sağ tık
  X Ölçeği: Otomatik seçimi X'i otomatiğe döndürür. Sıfırla X/Y1/Y2'nin tamamını otomatiğe alır.
- X/Y tutamaçlarıyla elle ayar tüm ölçüm türlerinde 0,1'lik adımlarla ilerler; her 4 piksel
  sürükleme bir adımdır. Yeni Başlat önceki yakınlaştırma, taşıma ve elle ayarlanmış
  sınırları sıfırlar. Yükleme akımı gerçek 0 A ölçümünden başlar; gerilim ölçümü korunur.
- Grafik boşken veya sabit yüklemede ortada açıklama/"veri yok" yazısı gösterilmez.
- Kanal, ızgara, noktalar, çizgi kalınlığı ve X/Y1/Y2 seçimleri tek satırdadır.
- Noktalar varsayılan açıktır: Y1 içi boş daire, Y2 içi boş üçgen kullanır. Eksen başlıkları
  grafiğe yaklaştırılmıştır. Eksen ve gösterge yazıları kalındır.
- Daire ve üçgen boyutları çizgi kalınlığıyla birlikte büyür; açıklama örnekleri ve nokta
  vurgulaması da aynı boyuta uyum sağlar. Kalın çizgi sembolleri örtmez.
- Gerilim ve akım eksenlerinde tek ondalık basamak gösterilir. Otomatik sınırlar 0,1'in
  katlarına yuvarlanır; eksen bölüntüleri 0,1'den küçük değildir ve aynı etiket tekrarlanmaz.
  Elle ayarlanan gerilim/akım üst sınırı da 0,1 hassasiyete oturur.
- Çizgi kalınlığı seçimi sayılar yerine çizgi önizlemeleriyle İnce / Az Kalın / Orta / Kalın gösterilir.
- Kanal başına son 3600 örnek tutulur; 10 Hz testte yaklaşık son 6 dakikadır.
- Batarya grafiğinde ilk ölçümden sonra en az 1 saniye arayla nokta eklenir; 3600 nokta
  yaklaşık son bir saati kapsar. Canlı göstergeler, kesim/kapasite hesabı ve veri kaydı 100 ms
  ölçümlerini kullanmaya devam eder.
- Analoglar test ayarlarının altındadır: kanal başına yalnızca Gerilim ve Akım bulunur.
- Tek ve çift kanalda göstergeler aynı küçük boyutta yan yanadır. Kanal 1 / Kanal 2
  başlıkları ve sabit satır yüksekliği, kanal grupları arasındaki gereksiz boşluğu kaldırır.
- Gerilim ölçeği ölçümün bir üst 10 V sınırıdır: 5 V için 0–10 V, 12 V için 0–20 V.
- CC/yükleme/batarya akım ölçeği ayar/hedef akımının üst 10 A sınırıdır: 21 A için 0–30 A.
  Düşük anlık akım yüzünden sürekli değişmez. CV/CR/CP için ölçülen akım esas alınır.
- Ölçek üst sınırları gerilimde 150 V, akımda 40 A'dır.
- Test ayarları daraltılmış ve sabit yükseklikte tutulmuştur; alan gereksiz yere uzamaz.
- Demo CC akımına yapay dalgalanma eklenmez; aynı adım dizisi ölçüme yansır.

## Ölçüm Verilerini Kaydetme

Boşta ölçüm zamanlayıcısı da **100 ms**'dir. Çalışan test kendi 100 ms ölçüm döngüsünü kullanır;
aynı kanala boşta ölçüm sorgusu gönderilmez. Seri yanıt süresi ve Windows zamanlaması gerçek
ölçüm aralıklarını uzatabilir. Çift kanalda sorgular sırayla yürür.

Veri yalnızca test sürerken kaydedilir. Bağlantıdan sonra veya test bittiğinde alınan canlı
ölçümler göstergeleri yeniler, kayda eklenmez. Her **Başlat eski kaydı temizler**. Bir kanalın
testi bitince o kanalın kaydı durur; diğer kanalda test sürüyorsa yalnızca onun kaydı devam eder.
Son test de bitince kayıt tamamen durur ve Data Kaydet ile dışa aktarılabilir.

Çıktıda sadece alttaki altı ölçüm bulunur: **Gerilim, Akım, Güç, Direnç, Kapasite, Süre**.
Başlıklar birim ve kanal içerir. Tek kanalda tek sayfalı Excel üretilir.
Çift kanalda çıktı Excel (.xlsx) biçimindedir: ilk sayfa **CH1**, ikinci sayfa **CH2**.
Her sayfada yalnızca kendi kanalının altı ölçüm sütunu ve kendi sıralı örnekleri vardır;
kanalların satırları karışmaz, diğer kanalın değerleri veya boş satırları eklenmez.
Kapasite tüm testlerde ölçülen akımdan
hesaplanır ve altı ondalıkla yazılır. Kimlik, seri numarası, referans, mod veya ek zaman damgası sütunu yoktur.
Kayıt RAM'de büyüyen bir listede tutulmaz; geçici dosyaya yazılır.

Data Kaydet yalnızca en az bir ölçüm varsa etkindir. Bütün cihazlarda kaydetme penceresi
yalnızca .xlsx sunar. CSV desteği kaldırılmıştır. Excel kurulumu gerekmez.
Excel hücreleri metin veya tarih olarak değil gerçek sayı olarak yazılır: ölçümler üç,
kapasite altı, süre bir ondalıkla gösterilir. Üst başlık sabittir ve filtrelenebilir.
Türkçe bölge ayarlı Excel'de sayılar virgüllü gösterilir. Kayıt dosyası büyükken de
satırlar akışla aktarılır; tüm veri RAM'e yüklenmez.
Excel'de Türkçe bölge ayarıyla örneğin `24,345` V ve `1,2` s gösterilir. Süre tarih
olarak yazılmaz. Başlıklar test başlangıcındaki arayüz diline göre oluşturulur. Kaydetme anına kadar
olan bütün ölçümler dışa aktarılır; grafiğin 3600 nokta sınırı veri dosyasına uygulanmaz.
Bağlantı kesilince kayıt kaydedilebilir; program kapanınca geçici kayıt silinir.

## Kaynak ve doğrulama

Visual Studio'da UniLoad.csproj açılabilir (.NET Framework 4.8 Developer Pack).

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File .\tests\run.ps1
```

MainForm.cs arayüzü, SerialConnection.cs SCPI taşımasını, LoadTests.cs ortak test döngüsünü,
DemoPort.cs sanal cihazı, ChartPanel.cs grafiği, TrafficLog.cs satır saran günlüğü,
MeasurementRecording.cs ölçüm kaydını, SpreadsheetExport.cs kanal başına sayfalı Excel
çıktısını, ChannelTestPanel.cs bağımsız kanal ayarlarını içerir.
WindowFrame.cs başlık çubuğunu; UiTheme.cs / ThemedControls.cs temayı; I18n.cs dil metinlerini;
UserPreferences.cs kalıcı tercihleri yönetir.

**650 kontrol geçti.** İki kanalda 0 V kesme ayarıyla sıfır başlangıç gerilimi ve
test sırasında 0 V'a düşüş de doğrulandı. 0 A başlangıcı, adımlar ve son hedef; her referans sonrası geri okuma;
programlanmış akım yerine ölçülen akımın çizilmesi; yanlış referansta durma; CC/kesme;
batarya süre ve kapasitesi; geciken sorguda süre kesimi; OFF doğrulama; bağımsız kanallar;
iptal/bağlantı; grafik etkileşimi ve dışa aktarma; küçük pencerede düzen ve günlük sarma doğrulandı.
Ek kontroller, eski ölçümde akım ayarının korunup tekrar okunmasını, adım başına tek gerçek nokta çizilmesini,
kalıcı hatada sonraki akıma geçilmeden yükün kapanmasını, 10 V/A ölçeklerini, sağ taraftaki V/A göstergelerini, tek satır
araç çubuğunu, normal bağlantıda İptal'in etkinleşmemesini ve olay/ham veri ayrımını doğrular.
CC/CV/CR/CP modları, her modda yanlış referansın yükü açmaması, sabit yüklemede grafiğin
boş kalması, batarya/klasik eksen varsayılanları, boşta 100 ms kayıt, dışa aktarım etkinliği ve
10.000 satırın eksiksiz dışa aktarımı/yeniden başlangıçta temizlenmesi de doğrulandı.
Ek olarak Türkçe/İngilizce bölge ayarlarında iki ondalık ayırıcı, CR/CP komut hassasiyeti,
bağımsız Y1/Y2 sürükleme, canlı ölçümde sabit sınırın korunması ve otomatiğe dönüş sınandı.
Çift kanal kontrolleri, grafik CH2'deyken CH1 Başlat ve grafik CH1'deyken CH2 Durdur akışlarını,
ayarların ve iki ölçüm satırının grafik seçiminden etkilenmemesini, eşzamanlı batarya testlerini,
bir kanalı durdurunca diğerinin çalışmaya devam etmesini ve tek kanal görünümüne dönüşü doğrular.
Son kontroller, minimum boyutta kaydırmasız görünümü, durum çubuğundaki kanal bilgisini,
X uçlarından sürükleyerek ayarı ve otomatiğe dönüşü, sadece altı ölçüm içeren Excel çıktısını ve
test bitiminden sonra boşta sorguların dosyayı büyütmemesini de doğrular.
Excel sayı biçimleri, klasik test kapasitesi, boş işaretçi merkezleri, sağ tuşla taşıma/menü
ayrımı, Başlat öncesi çizim olmaması, tema/dil geçişi ve yeniden açılışta tercihlerin geri
gelmesi de doğrulandı. Bu kontroller gerçek yük çıkışlarını açmaz; demo/benzetim kullanır.
Son arayüz kontrolleri Açık/Koyu metnini, koyu temada kilitli alanların okunaklılığını,
test süresinin boşta ilerlememesini ve bitişte donmasını, tüm eksenlerde 0,1'lik elle
ayarı, yeni testte sınırların sıfırlanmasını ve pencere düğmelerini doğrular.
Seçeneklerin her yeniden çiziminde zemin temizlenir; dil/tema değişiminde eski etiketler
üst üste kalmaz. Açık/koyu temada tekrarlı metin çizimi ve iki test çalışırken pencereyi
kapatma sınandı: her kanal için INP 0 gönderilip INP? ile OFF doğrulanmadan port bırakılmaz.
Ayarlanabilir adım süresi, yavaş adımda tek grafik noktası ve sürekli canlı ölçüm,
50 saniyelik adımda beklemeden gerilim kesimi, süre sınırlarının reddi ve batarya grafiğinin
bir saniye aralıkla çizilirken veri kaydının daha sık ölçüm tutması da doğrulandı.
İlk açılışta test çerçevesinin göstergelere taşmaması, bağlantısız koyu temada okunaklı
etiketler ve kilitli düzenleme, sağa hizalı mod metni, 50 ms adımlar ve temaya uyan günlük
de doğrulandı. Yük Modu ve TR/EN dahil açılır kutular tema rengiyle belirgin bir dış çizgi kullanır.
115200 dışındaki hızlarda port açılmaması, kimlik sorgusu yapılmaması, bağlantısız kırmızı
uyarı ve başarılı bağlantıda temizlenmesi, koyu tema/İngilizce uyarı da sınandı. Sıfır
referansıyla açılınca akım çekmeyen benzetimde giriş ilk pozitif referansta açılır;
0 → 0,100 → 0,200 → 0,300 A sırası ve arayüz grafiğindeki ilk pozitif nokta korunur.
İki kanalda 0,01/0,1/0,2 A adımları, her pozitif ayarda iki eski akım yanıtı ve bir
geçici yüksek akım yanıtıyla sınandı: gerçek 0 → adım → 2×adım sırası tamamlanmadan
sonraki ayar gönderilmez. Başlangıçtaki iki yanıtsız sorgu da tekrar okunur.
Y2 ve Excel çıktısında cihazın güç ofseti aynen korunur; güç yeniden hesaplanmaz.
Referans ve fazladan ölçülen güç seçimlerinin tüm eksenlerden kaldırılması sınandı.
Baud seçim kontrolü bulunmaz; bağlantı daima 115200 kullanır.
Hata günlüğünün durması, hata satırının korunması, iki testin ve veri kaydının sürmesi,
Devam Et/Temizle/seçeneği kaldırma ile devam ve dil/tema değişiminde bağlamın korunması
sınandı. Excel sayfa sırası, kanal ayrımı, boş kanallar, sayı/süre biçimleri, devam eden
kaydı dışa aktarma ve 10.000 örneğin eksiksizliği doğrulandı. XLSX ayrıca bağımsız
bir Excel dosyası okuyucusuyla sayısal türler ve satır sayıları açısından açılıp denetlendi.

Yeni fiziksel yükleme/test komutları gerçek cihazda çalıştırılmadı; benzetilmiş SCPI cihazı
ve demolarla doğrulandı. Önceki sürümde fiziksel UTL8211+ üzerinde COM10 / 115200 ile kimlik
ve ölçüm okuması doğrulanmıştı. Fiziksel UTL8212+ denenmedi.

preview klasöründeki grafikler demo/test verileridir. Güncel çalıştırılabilir dosya,
kaynak kod, derleme dosyaları ve destek dosyaları program klasörünün **v1.1** altına
yedeklenir; kopyalanan dosyalar SHA256SUMS.txt ile doğrulanır. Eski backup klasörü
kaldırılmıştır. Yedek, eski yedekleri veya üretilmiş test/önizleme verilerini içermez.

