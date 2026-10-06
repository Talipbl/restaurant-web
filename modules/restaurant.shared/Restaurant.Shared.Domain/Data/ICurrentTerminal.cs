using System;

namespace Restaurant.Shared.Data
{
    /// <summary>
    /// Siparişi FİİLEN açan satış terminali (kasa bilgisayarı, tablet).
    ///
    /// Şube ve terminal AYNI ŞEY DEĞİLDİR: sipariş numarası çakışmasın diye sayaç terminal başına
    /// tutulur. Şube bağlamı için <see cref="ICurrentOrganizationUnit"/> kullanılır.
    ///
    /// <see cref="Code"/> numaranın okunabilir parçasıdır (ör. "KASA1"), <see cref="Id"/> ise
    /// sayaç satırının anahtarıdır. İkisi ayrı tutulur çünkü terminal yeniden adlandırılabilir
    /// ama sayacın sürekliliği bozulmamalıdır.
    ///
    /// <see cref="ICurrentOrganizationUnit"/> gibi Singleton + AsyncLocal olmak zorundadır;
    /// scoped yapılırsa değer istekler arasında sızar.
    /// </summary>
    public interface ICurrentTerminal
    {
        Guid? Id { get; }

        string? Code { get; }

        /// <summary>Kapsam bitince önceki değere dönmek için IDisposable döner.</summary>
        IDisposable Change(Guid? terminalId, string? terminalCode);
    }
}
