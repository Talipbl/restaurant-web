using System;

namespace Restaurant.Web.Services.Dtos;

/// <summary>
/// bkz. REST-268 - YENİ üretilmiş davet linki.
///
/// Mevcut bir linki "okuma" diye bir şey yoktur: veritabanında yalnızca token'ın hash'i durur.
/// Bu yüzden linki görüntülemek her seferinde YENİ bir token üretir ve öncekini geçersiz kılar -
/// ön yüz bu davranışı kullanıcıya açıkça söylemelidir.
/// </summary>
public class TenantInviteLinkDto
{
    public string Link { get; set; } = string.Empty;

    public DateTime ExpiresAt { get; set; }

    /// <summary>
    /// E-posta gönderimi denendiyse sonucu. false ise link yine geçerlidir; host admin onu
    /// kendi kanalıyla iletebilir.
    /// </summary>
    public bool EmailSent { get; set; }
}
