using SatinAlma.Data;
using SatinAlma.Domain;
using SatinAlma.Workflow;

namespace SatinAlma.Endpoints;

/// <summary>
/// YALNIZCA DENEME İÇİN: kullanıcıyı arayüzden gelen X-User-Id başlığından okur, şifre sormaz.
/// Gerçek projede burayı oturum açma bilgisiyle (ClaimsPrincipal) değiştirin.
/// </summary>
public class CurrentUser(IHttpContextAccessor http, AppDb db)
{
    public async Task<User> GetAsync()
    {
        var header = http.HttpContext!.Request.Headers["X-User-Id"].ToString();
        return (int.TryParse(header, out var id) ? await db.Users.FindAsync(id) : null)
            ?? throw new WorkflowException("Kullanıcı seçilmemiş.");
    }
}
