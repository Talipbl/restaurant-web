using System;
using System.Collections.Generic;

namespace Restaurant.SiteController
{
    /// <summary>
    /// Kutunun kim olduğunu söyleyen yapılandırma. Kutu TEK KİRACI, TEK ŞUBE çalışır: kiracı ve
    /// şube istekten çözülmez, provizyonda sabitlenir (bkz. ADR.md → ŞUBE KUTUSU). Bu yüzden
    /// kutuda tenant resolver zinciri yoktur — `?__tenant=` gibi bir yolla kimlik doğrulamayı ezip
    /// başka kiracıya geçme yüzeyi hiç oluşmaz (REST-245'in kutudaki karşılığı).
    /// </summary>
    public class SiteControllerOptions
    {
        public const string SectionName = "SiteController";

        /// <summary>Kutunun hizmet verdiği kiracı. Boş bırakılamaz — doğrulama açılışta patlar.</summary>
        public Guid TenantId { get; set; }

        /// <summary>Kutunun hizmet verdiği şube (OrganizationUnit). Boş bırakılamaz.</summary>
        public Guid OrganizationUnitId { get; set; }

        /// <summary>Bu kutunun bulut tarafındaki kimliği; heartbeat ve senkron bunu kullanır (REST-281).</summary>
        public string? BoxId { get; set; }

        /// <summary>
        /// Kutunun LAN'a açtığı API ön ekleri. Modül referanslamak o modülün TÜM controller'larını
        /// da map'ler; kutu, kiracı ve host yönetimi uç noktalarını sunmamalıdır. Bu liste beyaz
        /// listedir: burada olmayan `/api/...` yolu 404 döner (bkz. ApiAllowListMiddleware).
        /// </summary>
        public List<string> AllowedApiPrefixes { get; set; } = new()
        {
            "/api/abp/application-configuration",
            "/api/account",
            "/api/orders",
            "/api/products",
            "/api/recipes",
            "/api/inventory",
            "/api/business-days",
            "/api/cash-sessions",
            "/api/branch-operation",
            "/api/organization-unit-context",
            "/api/session-lock",
            "/api/user-pin"
        };

        public void Validate()
        {
            if (TenantId == Guid.Empty)
            {
                throw new InvalidOperationException(
                    $"{SectionName}:{nameof(TenantId)} yapılandırılmadan kutu başlatılamaz. " +
                    "Kutu tek kiracı çalışır ve kiracıyı istekten çözmez.");
            }

            if (OrganizationUnitId == Guid.Empty)
            {
                throw new InvalidOperationException(
                    $"{SectionName}:{nameof(OrganizationUnitId)} yapılandırılmadan kutu başlatılamaz. " +
                    "Kutu tek şube çalışır ve şubeyi istekten çözmez.");
            }
        }
    }
}
