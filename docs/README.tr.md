# ✂️ Streamer.bot String Replace Helper (`sbot_stringreplace`)

🌐 **Diller:** [🇩🇪 Deutsch](README.de.md) · [🇺🇸 English](README.en.md) · [🇪🇸 Español](README.es.md) · [🇫🇷 Français](README.fr.md) · [🇧🇷 Português (BR)](README.pt-br.md) · **🇹🇷 Türkçe** · [🇳🇱 Nederlands](README.nl.md) · [🇵🇱 Polski](README.pl.md)

![Streamer.bot](https://img.shields.io/badge/Streamer.bot-v1.0.7%2B-blueviolet)
![C#](https://img.shields.io/badge/C%23-7.3%20%2F%20.NET%204.8-blue)
![Diller](https://img.shields.io/badge/Diller-8%20%2B%20custom-brightgreen)
![Version](https://img.shields.io/badge/Version-v2.1.0-0284c7)
![License](https://img.shields.io/badge/License-Apache--2.0-lightgrey)

> 🧩 **İpucu:** Bu eklenti **[Streamer.bot Plugin Center](https://github.com/neoshadow02/sbot_plugin_center)** üzerinden de tek tıkla kurulabilir ve güncel tutulabilir.

**Streamer.bot v1.0.7+** için yerel **çok dilli karanlık mod WPF ayar arayüzü**, **canlı kural düzenleyici ve test sandbox'ı**, **önbellekli `replacements.txt`**, **8 dilli sistem (`+ custom`)** ve **çift kanallı GitHub otomatik güncelleyici (`Stable` / `Dev` + Geri Alma)** içeren evrensel **metin temizleme ve değiştirme yardımcısı**.

---

## ✨ Öne Çıkanlar

- **🖥️ Çok Dilli Karanlık Mod WPF Ayar GUI'si (5 Sekme):** İlk açılışta otomatik olarak Windows görüntüleme dilinizi algılar (`de`, `en`, `es`, `fr`, `pt-br`, `tr`, `nl`, `pl`; varsayılan `en`), seçiminizi kaydeder ve `custom` modunda arayüzü İngilizce tutarken sohbette özel metinlerinizi gönderir.
- **⚡ 3 Esnek Değiştirme Modu:** Tekli değiştirme (`%findText%` / `%replaceText%`), satır içi kurallar (`%filterRules%`) ve önbellekli `replacements.txt` (`%cleanedText%` çıktısı ile).
- **🧹 Satır Sonu ve Boşluk Temizleme:** Hem literal `\n` hem gerçek satır sonlarını değiştirir, `$` karakterini güvenli işler ve çoklu boşlukları tek boşluğa indirger.
- **💾 Merkezi JSON Kalıcılığı ve Otomatik Yedekler:** `plugins\sbot_stringreplace\data\settings.json` altında atomik kayıt (son 10 yedek saklanır).
- **🔄 Çift Kanallı GitHub Güncelleyici (Sadece Yayıncı):** `!strReplaceUpdate [stable|dev]` ve `!strReplaceGetUpdate [force] [full] [stable|dev]` (`SHA256SUMS` doğrulaması ve geri alma dahil).

---

## 🚀 Hızlı Başlangıç ve Kurulum (Tek Tıkla İçe Aktarma)

1. [`import.sb`](../import.sb) içindeki tam metni kopyalayın → **Streamer.bot** → **Import** → **Ctrl+V** → **Import**.
2. **`[String Replace] - Core - Main Engine`** → **Execute C# Code** → **References** sekmesi → **Find Refs** → **Save and Compile**.
3. **`[String Replace] - Settings GUI - Open GUI`** → sağ tık → **Test Trigger** → kuralları düzenleyin → **💾 Kaydet**.
4. **Commands** altında `!strReplaceUpdate` ve `!strReplaceGetUpdate` komutlarını etkinleştirin.

*(Güncellemeler için tüm ayarları ve kuralları koruyan [`update.sb`](../update.sb) dosyasını **Overwrite Existing** ile kullanın.)*

---

## 🎮 Kullanım ve Argümanlar

**Core → Arguments → Set Argument** ile argümanları ayarlayın ve **`[String Replace] - Core - Main Engine`** üzerinde **`Execute`** metodunu çağırın. Sonuç: **`%cleanedText%`**.

| Argüman | Tür | Açıklama |
| :--- | :--- | :--- |
| `%inputText%` | `string` | Ana giriş metni (yedek: `%rawInput%` → `%message%`). |
| `%findText%` / `%replaceText%` | `string` | İsteğe bağlı tekli değiştirme (büyük/küçük harf duyarsız). |
| `%filterRules%` | `string` | `;` veya yeni satırla ayrılmış satır içi kurallar. |
| `%filePath%` | `string` | Özel kural dosyası yolu (isteğe bağlı). |
| `%reloadCache%` | `bool` | Kural dosyasını diskten anında yeniden yükler. |
| **`%cleanedText%`** *(Çıktı)* | `string` | Temizlenmiş çıktı metni. |

---

## 🌍 Çoklu Dil Desteği (8 Dil + `custom`)

- **İşletim Sistemi Dili Algılama:** İlk açılışta Windows dilini otomatik kullanır (`de`, `en`, `es`, `fr`, `pt-br`, `tr`, `nl`, `pl`; varsayılan `en`).
- **Kayıtlı Tercih:** **2. Dil ve Metinler** sekmesinde dil değiştirildiğinde GUI anında güncellenir ve kaydedildiğinde kalıcı olur.
- **`custom` Modu:** GUI İngilizce (`en`) olarak gösterilir, sohbet mesajları özel şablonlarınızı kullanır.

---

## 📄 Lisans

**Apache-2.0** lisansı altındadır – ayrıntılar için [LICENSE](../LICENSE).
