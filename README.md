# Widgy

Windows için masaüstü widget'ları. Program açılınca seçim penceresi gelir: istediğin karta tıkla, widget hemen masaüstüne gelsin. Birden fazla seçebilirsin; yeniden tıklayınca gider. Seçimin hatırlanır.

| Widget | Ne yapar |
|---|---|
| **Pinkie** | Spiralli not defteri |
| **Limitler** | Claude, Gemini ve ChatGPT (Codex) plan limitlerin |
| **Müzik** | Çalan parçanın kapağı, adı ve düğmeleri |
| **Hava** | Sıcaklık, yağışın saati, önümüzdeki dört saat ve beş gün |

Sürüm: 0.11.1

Seçim penceresi sonradan Başlat menüsündeki Widgy'den ya da saatin yanındaki simgeye tıklayınca açılır.

## Kurulum

64 bit Windows 10 (1809 ve sonrası) ya da 11 ve internet bağlantısı yeter. Yönetici yetkisi gerekmez.

1. [Widgy-Setup.exe](https://github.com/mew1010/Widgy/releases/latest/download/Widgy-Setup.exe) dosyasını indirip açın.
2. **Kur**'a basın. Windows uyarı verirse **Ek bilgi › Yine de çalıştır**'ı seçin.

Kurucu kaynağı bu depodan indirir, bilgisayarda derler, `%LOCALAPPDATA%\Programs\Widgy` içine kurar, Başlat menüsüne ve masaüstüne simgesini koyar, Windows ile başlatır (seçim penceresinden kapatılır). Widgy açıkken saatte bir yeni sürüme bakar, varsa bir kez haber verir; bildirime, seçim penceresindeki ya da Limitler'in ayarlarındaki **Güncelle**'ye ya da saatin yanındaki simgenin menüsündeki **Güncelle**'ye tıklayınca kendini yeniler ve açılır. Kurucuyu yeniden çalıştırmak da günceller. Kaldırmak için **Ayarlar › Uygulamalar › Widgy › Kaldır**. Güncelleme de kaldırma da notlara dokunmaz.

Eskiden ayrı kurduğun Pinkie ya da LimitWidget varsa kurucu ikisini de siler, yerlerine Widgy geçer: notların, limit ayarların ve geçmişin kalır, kurulu olanlar seçili gelir.

## Pinkie

- Her not sayfaları olan bir defterdir. Sayfa sol alt köşesinden çekilerek çevrilir ya da yırtılır; yırtılan kağıt ayrı bir not olur ve deftere geri takılabilir.
- Dört yazı tipi, dört kalem rengi, fosforlu kalem, kalın, italik, altı çizili ve silgi.
- Yapılacaklar listesi, son tarih, hatırlatıcı.
- Sayfa ayraçları, kağıt türleri, defter renkleri.
- `Ctrl+V` ile resim yapıştırma; resimler sayfada bantlı durur. Sekiz çeşit çıkartma.
- Sayfa şablonları: alışveriş, haftalık plan, toplantı notu ve kendi sayfaların.
- `=` ile biten satırda hesap, yazıdaki tarihten hatırlatıcı kurma.
- İçindekiler, ay yaprağı, yırtılan kağıtlar için kapak cebi, isteğe bağlı kağıt sesleri.
- Ekran kenarına yapışma, başlığa çift tıklayınca katlanma, üstte tutma.
- Sayfayı PNG, defteri PDF olarak kaydetme.
- Bütün notlarda arama ve çöp kutusu.
- Son halini hatırlar: çarpıyla kapattığın defter kapalı, açık olan bıraktığın yerde kalır. Hepsini saatin yanındaki simgeye sağ tıklayıp **Notları göster** açar.
- İsteğe bağlı: her programda sağ tıkla seçili yazıyı nota ekleme (çark menüsünden kapatılır).

| Kısayol | İş |
|---|---|
| `Ctrl+Alt+N` | Her yerden yeni defter |
| `Ctrl+N` | Defter öndeyken yeni defter |
| `Ctrl+F` | Notlarda ara |
| `Ctrl+PageUp` / `Ctrl+PageDown` | Önceki / sonraki sayfa |

## Limitler

- Ekranın kenarına yapışık bir çubuk olarak durur. Zemini saydam siyahtır.
- Hesap başına iki halka: içte 5 saatlik, dışta ince gri haftalık limit. Halkanın üstüne gelince yüzdeler sıfırlanmaya kalan süreyle açılır; açılan kutuya tıklayınca açık kalır, halkaya tıklayınca limitler yenilenir.
- 5 saatlik limitin sıfırlanmasına 20 dakikadan az kalınca, küçük görünümde haftalık yüzdenin yerine kalan süre yazar.
- Kullanmadığın hesabı halkasındaki çarpıyla gizle; Ayarlar › Hesaplar'dan geri gelir.
- Alttaki dişli paneli açar: son 7 gün ve ayarlar.
- Sürükleyince ekranın sağ, sol ya da üst kenarında istediğin yere yapışır.
- %70, %90 ve sıfırlanma bildirimleri; saatin yanındaki simgede yüzde.
- Dakikada bir yenilenir. Ayarlar: boyut, hesap gizleme, bildirimler, hep üstte (saatin yanındaki simgelerin menüsünde de var). Aynı ekrandaki tam ekran oyun ve videoda gizlenir.

Hesap eklemek için widget'ta **＋** yazan halkaya tıkla. Gereken resmi komut satırı aracı (Claude Code, Antigravity CLI ya da Codex CLI) yoksa kendi sitesinden kurulur, sonra tarayıcıda giriş açılır. ChatGPT bölümü Codex limitini gösterir, sohbetteki mesaj limitini değil.

Şifre ve token widget'tan geçmez; limitleri resmi araçlar okur. Ayarlar (`widget.json`) ve son 7 günün yüzdeleri (`gecmis.jsonl`) yalnızca kurulum klasöründeki `LimitWidget` içinde durur; Widgy kaldırılınca silinir.

## Mıknatıs

Sürüklediğin Müzik ya da Hava kartı veya defter ötekinin kenarına yaklaşınca yapışır; bitişik duranlar birlikte taşınır. Ayırmak için `Ctrl` basılıyken sürükle. Hepsi Limitler'in çubuğuna yapışabilir, ama çubuk ekranın kenarında kalır, onlarla taşınmaz.

Hava kartı ekranın kenarlarına ve köşelerine de yapışır.

## Müzik

- Çalan parçanın kapağını, adını ve sanatçısını gösterir; önceki, çal/duraklat, sonraki, karışık çalma ve tekrar düğmeleri vardır.
- İlerleme çubuğu tıkladığın ya da sürüklediğin yere sarar; oynatıcı süre bildirmiyorsa soluk kalır.
- Ses çubuğu fare hoparlörün üstüne gelince açılır, hoparlöre tıklayınca ses kapanır. Çubuk oynatıcının kendi sesini ayarlar; oynatıcı Windows'un ses karıştırıcısında bulunamazsa bilgisayarın sesini. Fare tekerleği de sesi değiştirir.
- Sanatçı adına tıklayınca oynatıcı açılır: Spotify'da sanatçı (hesap bağlı değilse arama), öteki oynatıcıların penceresi öne gelir.
- Dişliden ya da sağ tıkla: boyut, zemin (kapak, siyah, saydam), hep üstte.
- Spotify, tarayıcı ve Windows'un medya denetimine bildiren öteki oynatıcılarla çalışır. Hesap bağlamak gerekmez; Spotify hesabı bağlanmadıkça internete çıkmaz.
- İsteğe bağlı: dişliden **Spotify hesabını bağla…** Çalan çalma listesinin adı dişlinin altında görünür, tıklayınca şarkıları açılır, seçtiğin çalar. Spotify Premium ve bir kez açılan ücretsiz bir uygulama kaydı ister; adımlar pencerede yazar. Spotify'ın kendi hazırladığı listelerin adı ve şarkıları gelmez. Giriş anahtarı bilgisayarında, Windows hesabına şifreli durur.
- Masaüstünde durur; sürüklediğin yeri hatırlar. Oynatıcının desteklemediği düğme soluk kalır.

## Hava

- Küçük kartta şimdiki sıcaklık, yanında gri olarak bugünün en düşüğü, şehir ve yağışın ne zaman başlayacağı ya da dineceği yazar. Yağış beklenmiyorsa havanın durumu yazar.
- Fare üstüne gelince büyür: önümüzdeki dört saat ve yarından başlayan beş gün.
- Şehri Windows'un konumundan bulur (en yakın il); konum kapalıysa Mersin gelir. Şehrin adına tıklayıp başkasını seçebilirsin: iller hemen süzülür, üç harften sonra ilçeler ve yurt dışı da çıkar.
- Dişliden ya da sağ tıkla: şehir, boyut, hep üstte. Zemini saydam siyahtır.
- Yarım saatte bir yenilenir. İnternet yoksa son bilgi kalır, ne kadar eski olduğu yazar. Bilgi [Open-Meteo](https://open-meteo.com)'dan gelir (CC BY 4.0); hesap gerekmez, oraya yalnızca şehrin koordinatı ve aradığın ad gider.

## Derleme

Windows 10 ya da 11 yeter. Derleyici Windows'un içindeki .NET Framework 4 ile gelir, bir şey kurmak gerekmez.

```powershell
powershell -NoProfile -STA -ExecutionPolicy Bypass -File derle.ps1
```

Betik `Widgy.exe` dosyasını üretir, ardından kayıt ve yükleme testlerini çalıştırır. Sonunda `OK` yazar.

## Notlar nerede

Belgeler klasöründeki `Yapışkan Notlar` klasöründe: yazılar `notlar.json`, kendi şablonların `sablonlar.json`, resimler `Resimler`. Notlar bilgisayardan çıkmaz; aşağıdaki eşitleme ayarlanırsa yazılar (resimler hariç) kendi sunucuna gider.

## Claude'a okutma (isteğe bağlı)

Pinkie, notların salt okunur bir kopyasını SSH ile kendi Linux sunucuna gönderebilir. Sunucudaki bir MCP köprüsü bu kopyayı Claude'a okutur, Claude'un eklediği notları da sıraya koyar.

1. `sunucu/pinkie.py` dosyasını sunucuda `~/EvPaneliMCP/pinkie.py` yoluna koy.
2. Sunucuya parolasız SSH anahtarıyla bağlanabildiğini dene.
3. Not klasöründe `claude-esitleme.txt` dosyası oluştur, içine `kullanici@adres` yaz.

Dosya yoksa hiçbir şey gönderilmez. MCP köprüsü bu depoda yok; `pinkie.py` içindeki `oku` ve `ekle` işlevlerini kendi köpründen çağırabilirsin.

## Lisans

MIT
