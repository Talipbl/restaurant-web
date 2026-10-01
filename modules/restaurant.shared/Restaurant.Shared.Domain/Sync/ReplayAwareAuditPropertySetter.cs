using Volo.Abp;
using Volo.Abp.Auditing;
using Volo.Abp.DependencyInjection;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Timing;
using Volo.Abp.Users;

namespace Restaurant.Shared.Sync;

/// <summary>
/// Senkron komutu kapsamında oluşturulan kayıtların <c>CreationTime</c>'ını operasyon zamanına bağlar.
///
/// Kutu komut sonucunu (<c>creationTime</c> dâhil) payload'a dondurur, bulut replay'de aynı sonucu
/// üretmek zorundadır. Oluşturma zamanı her iki tarafta "kaydın eklendiği an" olursa değerler asla
/// tutmaz ve alt kayıt oluşturan her komut (ör. <c>AddCashMovement</c>) kalıcı
/// <c>ReplayResultMismatch</c> alır. Kutuda yakalanan zaman, bulutta zarfın <c>OccurredAt</c>'i
/// aynı değer olduğundan iki taraf da aynı zamanı yazar.
/// </summary>
[Dependency(ReplaceServices = true)]
[ExposeServices(typeof(IAuditPropertySetter))]
public class ReplayAwareAuditPropertySetter : AuditPropertySetter
{
    public ReplayAwareAuditPropertySetter(ICurrentUser currentUser, ICurrentTenant currentTenant, IClock clock)
        : base(currentUser, currentTenant, clock)
    {
    }

    protected override void SetCreationTime(object targetObject)
    {
        var operationTime = ReplayContext.CurrentOperationTime;
        if (operationTime.HasValue &&
            targetObject is IHasCreationTime objectWithCreationTime &&
            objectWithCreationTime.CreationTime == default)
        {
            ObjectHelper.TrySetProperty(objectWithCreationTime, x => x.CreationTime, () => Clock.Normalize(operationTime.Value));
            return;
        }

        base.SetCreationTime(targetObject);
    }
}
