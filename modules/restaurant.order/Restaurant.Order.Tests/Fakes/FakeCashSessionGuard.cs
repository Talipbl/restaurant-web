using Restaurant.Shared;
using Restaurant.Shared.Organizations;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Volo.Abp;

namespace Restaurant.Order.Tests.Fakes
{
    /// <summary>
    /// bkz. REST-216/217 - OrderAppService.AddPaymentAsync artık nakit ödemede
    /// ICashSessionGuard.GetOpenSessionIdAsync'e bakıyor. Bu paketteki testler kasa oturumu akışını
    /// (bkz. Restaurant.Shared.Tests.DomainServices.CashSessionManager_Tests) değil ödeme
    /// davranışını doğruluyor - bu yüzden varsayılan olarak HER kasiyer için sabit bir açık oturum
    /// döndüren bu hafif test double'ı kullanılır (FakeBusinessDayGuard ile AYNI desen). "Oturum
    /// yok" senaryosunu doğrulayan tek test SetNoSession ile bunu geçersiz kılar.
    /// </summary>
    public class FakeCashSessionGuard : ICashSessionGuard
    {
        public static readonly Guid DefaultSessionId = Guid.Parse("11111111-1111-1111-1111-111111111111");

        private readonly HashSet<Guid> _cashiersWithoutSession = new();

        public void SetNoSession(Guid cashierUserId) => _cashiersWithoutSession.Add(cashierUserId);

        public void SetHasSession(Guid cashierUserId) => _cashiersWithoutSession.Remove(cashierUserId);

        public Task<Guid?> GetOpenSessionIdAsync(Guid cashierUserId)
        {
            Guid? sessionId = _cashiersWithoutSession.Contains(cashierUserId) ? null : DefaultSessionId;
            return Task.FromResult(sessionId);
        }

        public Task EnsureCashSessionOpenAsync(Guid cashierUserId)
        {
            if (_cashiersWithoutSession.Contains(cashierUserId))
            {
                throw new BusinessException(SharedErrorCodes.CashSessionNotOpen)
                    .WithData("CashierUserId", cashierUserId);
            }

            return Task.CompletedTask;
        }
    }
}
