using Restaurant.Order.Entities;
using System;
using System.Threading;
using System.Threading.Tasks;
using Volo.Abp.Domain.Repositories;

namespace Restaurant.Order.Repositories
{
    /// <summary>
    /// bkz. REST-294 - sipariş numarası sayacının doğal anahtarla (şube + terminal + gün)
    /// aranması için özel repository.
    ///
    /// Neden `IRepository<OrderSequence, Guid>` yetmiyor: doğal anahtarla arama LINQ sorgusu
    /// gerektirir ve <c>FirstOrDefaultAsync</c> change tracker'a BAKMAZ. Aynı Unit of Work
    /// içinde ikinci bir sipariş açıldığında, henüz veritabanına yazılmamış sayaç satırı
    /// sorguda görünmez ve ikinci bir satır eklenir — unique index ihlali ya da (index
    /// olmasaydı) iki ayrı sayaç. Bu, projede daha önce bedeli ödenmiş bir tuzaktır.
    /// </summary>
    public interface IOrderSequenceRepository : IRepository<OrderSequence, Guid>
    {
        /// <summary>
        /// Doğal anahtara karşılık gelen sayacı döner; yoksa <paramref name="factory"/> ile
        /// oluşturup change tracker'a ekler. Önce bellekteki (henüz kaydedilmemiş) satırlara,
        /// sonra veritabanına bakar.
        /// </summary>
        Task<OrderSequence> GetOrCreateAsync(
            Guid organizationUnitId,
            Guid? terminalId,
            DateTime sequenceDate,
            Func<OrderSequence> factory,
            CancellationToken cancellationToken = default);
    }
}
