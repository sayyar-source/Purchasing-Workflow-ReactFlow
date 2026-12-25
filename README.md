# Satın alma onay akışı, React Flow ile (örnek proje)

**Akış motoru:** kendi yazdığımız onay motoru · **Çizim ekranı:** React Flow · ASP.NET Core 10, EF Core, SQLite

Akışı ekrandan sürükle-bırak çizilen onay süreci. Aynı sürecin Elsa Workflows ile yazılmış hali: [Purchasing-Workflow-Elsa](https://github.com/sayyar-source/Purchasing-Workflow-Elsa).

## Çalıştırma

Gereken: .NET 10 SDK. Node.js yalnızca arayüz kodunu değiştirecekseniz gerekir.

- `calistir.cmd` dosyasına çift tıklayın, ya da
- `dotnet run --project src/Api` yazıp http://localhost:5080 adresini açın.

Veritabanı ilk açılışta kendiliğinden oluşur. Baştan başlamak için uygulamayı kapatıp `src/Api/satinalma.db` dosyasını silin.

## Deneyin

Şifre yok; sağ üstteki listeden kullanıcı değiştirirsiniz. Belge ekranındaki "... olarak devam et" düğmesi de sıradaki onaycıya geçirir.

1. **Onay:** Talepler > Dizüstü bilgisayar. Sırayla Elif, Mehmet ve Zeynep olarak onaylayın.
2. **Revize:** Bir onayda açıklama yazıp "Revize iste" deyin. Belge açana döner, düzeltilince onaylar baştan başlar.
3. **Fiyat limiti:** Elif olarak Teklifler > Teklif aç. 50.000 TL ve altı, Murat'ın onayından sonra siparişe dönüşür. Üstü ayrıca Zeynep'e gider.
4. **Tasarımcı:** Deniz olarak Akış tasarımcısı'nı açın, limiti değiştirin veya yeni bir Onay kutusu ekleyip okları bağlayın, sonra Yayınla deyin.

| Kullanıcı | Görevi |
|---|---|
| Ayşe, Burak | Talep açar (amirleri Mehmet) |
| Elif, Can | Talep onayı verir, teklif açar |
| Mehmet | Amir onayı |
| Murat | Teklif onayı |
| Zeynep | Üst yönetici onayı |
| Deniz | Akışı değiştirir |

## Kurallar

- Reddederken ve revize isterken açıklama zorunludur. Red süreci bitirir.
- Kimse kendi belgesini onaylayamaz. Bir adıma onaycı bulunamıyorsa belge baştan açılmaz.
- Bir adımın birden çok adayı varsa ilk karar veren yeterlidir.
- Bir talepte aynı anda tek açık teklif olur. Teklif reddedilirse yenisi açılabilir.
- Her yayın yeni bir versiyondur. Başlamış süreçler başladıkları versiyonla biter.

## Kod nerede?

| Dosya | İçinde ne var |
|---|---|
| `src/Api/Workflow/WorkflowEngine.cs` | Motor: başlat, karar ver, tekrar gönder |
| `src/Api/Workflow/Rules.cs` | Onaycı bulma ve koşul hesaplama |
| `src/Api/Workflow/GraphValidator.cs` | Yayın öncesi kontrol |
| `src/Api/Domain/Entities.cs` | Tablolar |
| `src/Api/Data/Seed.cs` | Deneme kullanıcıları ve hazır iki akış |
| `src/web/src/pages/Designer.tsx` | Sürükle-bırak tasarımcı |
| `tests/Engine.Tests` | Motor testleri (`dotnet test`) |

**Yeni onaycı kuralı** (ör. departman müdürü): `Rules.cs` içindeki `ApproverRules` sınıfına ve `src/web/src/flow/graph.ts` içindeki `approvers` listesine ekleyin.

**Arayüzü değiştirmek:** API çalışırken `src/web` klasöründe `npm install` ve `npm run dev`. Bitince `npm run build`, çıktıyı `src/Api/wwwroot` klasörüne yazar.

## Gerçek projeye geçmeden önce

- **Oturum açma:** Kullanıcı şu an `X-User-Id` başlığından okunuyor, yani herkes herkesin yerine geçebilir. `Endpoints/CurrentUser.cs` dosyasını kendi oturum sisteminize bağlayın. Okuma uçlarına da yetki kontrolü ekleyin; şu an herkes bütün belgeleri görür.
- **SQL Server'a geçmek:** `Microsoft.EntityFrameworkCore.SqlServer` paketini ekleyin, `Program.cs` içinde `UseSqlite` yerine `UseSqlServer` yazın, bağlantı cümlesini değiştirin. Bu geçiş denenmedi.
- **Migration:** Tablolar `EnsureCreated` ile oluşuyor. Kalıcı veri için EF Core migration kullanın.
- **Eksikler:** E-posta bildirimi, vekâlet ve süre aşımı hatırlatması yok.
