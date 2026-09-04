using Restaurant.Shared.Enums;
using Restaurant.Shared.Organizations;
using System;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Shared.Entities
{
    /// <summary>
    /// bkz. REST-281 - kutuya bağlı bir satış terminali (kasa bilgisayarı, tablet). Terminal,
    /// kutunun LAN'ında yaşayan bir istemcidir; kendi veritabanı yoktur.
    /// </summary>
    public class HardwareTerminal : FullAuditedAggregateRoot<Guid>, IMultiTenant, IMultiOrganizationUnit
    {
        public Guid? TenantId { get; set; }

        public Guid OrganizationUnitId { get; set; }

        public Guid SiteControllerBoxId { get; private set; }

        public string Name { get; private set; }

        public DateTime? LastSeenAt { get; private set; }

        public bool IsEnabled { get; private set; }

        protected HardwareTerminal() { }

        public HardwareTerminal(Guid id, Guid organizationUnitId, Guid siteControllerBoxId, string name) : base(id)
        {
            OrganizationUnitId = organizationUnitId;
            SiteControllerBoxId = siteControllerBoxId;
            SetName(name);
            IsEnabled = true;
        }

        public void SetName(string name)
        {
            Name = Check.NotNullOrWhiteSpace(name, nameof(name), SiteControllerConsts.MaxNameLength);
        }

        public void RecordSeen(DateTime now) => LastSeenAt = now;

        public void Enable() => IsEnabled = true;

        public void Disable() => IsEnabled = false;
    }

    /// <summary>
    /// bkz. REST-281 - kutuya bağlı bir cihaz (yazıcı, çekmece, ÖKC, barkod okuyucu).
    ///
    /// <see cref="DriverKey"/> hangi adaptörün kullanılacağını söyler (ör. "escpos-network",
    /// "simulator"); <see cref="ConnectionInfo"/> ise o adaptörün anlayacağı bağlantı bilgisidir
    /// (IP:port, USB yolu). Bulut bu iki alanı YORUMLAMAZ, yalnızca taşır — cihaz bilgisi
    /// adaptörün işidir ve yeni bir cihaz modeli bulut şemasını değiştirmemelidir.
    ///
    /// Sağlayıcı sırları (ÖKC anahtarı vb.) BURADA TUTULMAZ; bağlantı bilgisi sır içermez.
    /// </summary>
    public class Device : FullAuditedAggregateRoot<Guid>, IMultiTenant, IMultiOrganizationUnit
    {
        public Guid? TenantId { get; set; }

        public Guid OrganizationUnitId { get; set; }

        public Guid SiteControllerBoxId { get; private set; }

        public DeviceKind Kind { get; private set; }

        public string Name { get; private set; }

        public string DriverKey { get; private set; }

        public string? ConnectionInfo { get; private set; }

        public bool IsEnabled { get; private set; }

        /* ========================================
         * Kutunun bildirdiği son sağlık durumu
         * ======================================== */

        public DateTime? LastHealthAt { get; private set; }

        public bool LastReachable { get; private set; }

        /// <summary>Erişilebilir ama hazır değil (ör. kâğıt bitmiş) - uyarı üretir, satışı durdurmaz.</summary>
        public bool LastReady { get; private set; }

        public string? LastHealthDetail { get; private set; }

        protected Device() { }

        public Device(
            Guid id,
            Guid organizationUnitId,
            Guid siteControllerBoxId,
            DeviceKind kind,
            string name,
            string driverKey,
            string? connectionInfo
        ) : base(id)
        {
            OrganizationUnitId = organizationUnitId;
            SiteControllerBoxId = siteControllerBoxId;
            Kind = kind;
            SetName(name);
            SetDriver(driverKey, connectionInfo);
            IsEnabled = true;
        }

        public void SetName(string name)
        {
            Name = Check.NotNullOrWhiteSpace(name, nameof(name), SiteControllerConsts.MaxNameLength);
        }

        public void SetDriver(string driverKey, string? connectionInfo)
        {
            DriverKey = Check.NotNullOrWhiteSpace(driverKey, nameof(driverKey), SiteControllerConsts.MaxDriverKeyLength);

            if (connectionInfo is { Length: > SiteControllerConsts.MaxConnectionInfoLength })
            {
                throw new ArgumentException(
                    $"ConnectionInfo cannot exceed {SiteControllerConsts.MaxConnectionInfoLength} characters");
            }

            ConnectionInfo = connectionInfo;
        }

        public void RecordHealth(DateTime now, bool isReachable, bool isReady, string? detail)
        {
            LastHealthAt = now;
            LastReachable = isReachable;
            LastReady = isReady;
            LastHealthDetail = detail;
        }

        public void Enable() => IsEnabled = true;

        public void Disable() => IsEnabled = false;
    }
}
