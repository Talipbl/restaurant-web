using System;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Shared.Entities
{
    /// <summary>
    /// bkz. REST-297 - şube kutusunda yapılan giriş denemelerinin denetim izi.
    ///
    /// <para>
    /// <b>Neden ayrı bir tablo:</b> <see cref="SessionLockAuditLog"/> oturum kilidi olaylarını
    /// tutar ve olay türleri (kilitlendi/açıldı) giriş denemesine uymaz. Daha önemlisi, giriş
    /// denemesi <b>kullanıcı bilinmeden</b> de kaydedilebilmelidir: yanlış bir kullanıcı adıyla
    /// yapılan deneme, tam da görülmesi gereken şeydir ve <c>UserId</c> zorunlu bir tabloya
    /// yazılamaz.
    /// </para>
    ///
    /// <para>
    /// <b>Kayıt kutuda oluşur ve kutuda kalır;</b> buluta taşınması komut replay altyapısıyla
    /// yapılacak (bkz. REST-298/299). O gelene kadar iz yalnız şubede sorgulanabilir — bu bilinçli
    /// bir eksiklik, çünkü kaydı şimdi buluta itmek için ikinci bir senkron kanalı açmak
    /// gerekirdi.
    /// </para>
    /// </summary>
    public class BranchBoxLoginAuditLog : CreationAuditedEntity<Guid>, IMultiTenant
    {
        public Guid? TenantId { get; private set; }

        public Guid OrganizationUnitId { get; private set; }

        /// <summary>
        /// Denemenin kullanıcısı. <b>Bilinmeyen kullanıcı adında <c>null</c>'dır</b> ve kayıt yine
        /// tutulur: "olmayan kullanıcılarla deneniyor" bir saldırı işaretidir, kaydı atlamak tam
        /// da görülmesi gereken deseni kör ederdi.
        /// </summary>
        public Guid? UserId { get; private set; }

        /// <summary>
        /// Denenen kullanıcı adı, yazıldığı gibi. Kullanıcı bulunamadığında elde kalan tek
        /// tanımlayıcı budur.
        /// </summary>
        public string UserName { get; private set; } = string.Empty;

        public bool IsSuccessful { get; private set; }

        /// <summary>
        /// Başarısızlık sebebinin hata kodu (<c>Shared:BranchBoxLogin:*</c>). Başarılı denemede
        /// <c>null</c>'dır. <b>PIN hiçbir koşulda yazılmaz</b> — ne düz metin ne hash'i; denetim
        /// izinin amacı sırrı saklamak değil, denemeyi görünür kılmaktır.
        /// </summary>
        public string? FailureCode { get; private set; }

        public string? IpAddress { get; private set; }

        protected BranchBoxLoginAuditLog()
        {
        }

        public BranchBoxLoginAuditLog(
            Guid id,
            Guid organizationUnitId,
            Guid? userId,
            string userName,
            bool isSuccessful,
            string? failureCode,
            string? ipAddress) : base(id)
        {
            OrganizationUnitId = organizationUnitId;
            UserId = userId;
            UserName = Truncate(userName, BranchBoxLoginAuditLogConsts.MaxUserNameLength);
            IsSuccessful = isSuccessful;
            FailureCode = failureCode;
            IpAddress = ipAddress;
        }

        private static string Truncate(string value, int maximumLength)
        {
            if (string.IsNullOrEmpty(value))
            {
                return string.Empty;
            }

            return value.Length <= maximumLength ? value : value.Substring(0, maximumLength);
        }
    }

    public static class BranchBoxLoginAuditLogConsts
    {
        public const int MaxUserNameLength = 256;

        public const int MaxFailureCodeLength = 128;

        public const int MaxIpAddressLength = 64;
    }
}
