using Volo.Abp;
using Volo.Abp.Auditing;
using Volo.Abp.DependencyInjection;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Timing;
using Volo.Abp.Users;

namespace Restaurant.Shared.Sync;

/// <summary>
/// Şube işlemi ya da senkron komutu kapsamında oluşturulan kayıtların <c>CreationTime</c>'ını işlem zamanına bağlar.
///
/// Kutu komut sonucunu (<c>creationTime</c> dâhil) payload'a dondurur, bulut replay'de aynı sonucu
/// üretmek zorundadır. Oluşturma zamanı her iki tarafta "kaydın eklendiği an" olursa değerler asla
/// tutmaz ve alt kayıt oluşturan her komut (ör. <c>CreateGoodsReceipt</c>) kalıcı
/// <c>ReplayResultMismatch</c> alır. Kutuda yakalanan zaman, bulutta zarfın <c>OccurredAt</c>'i
/// aynı değer olduğundan iki taraf da aynı zamanı yazar.
///
/// <para>
/// Yukarı kanal projeksiyonunda (<see cref="SyncProjectionScope"/>) yansıtılan aggregate'in hiçbir denetim alanına dokunmaz:
/// oluşturan, değiştiren, silen ve zamanları kutudan gelen durumdadır.
/// </para>
/// </summary>
[Dependency(ReplaceServices = true)]
[ExposeServices(typeof(IAuditPropertySetter))]
public class ReplayAwareAuditPropertySetter : AuditPropertySetter
{
    public ReplayAwareAuditPropertySetter(ICurrentUser currentUser, ICurrentTenant currentTenant, IClock clock)
        : base(currentUser, currentTenant, clock)
    {
    }

    public override void SetCreationProperties(object targetObject)
    {
        if (!SyncProjectionScope.IsProjected(targetObject))
        {
            base.SetCreationProperties(targetObject);
        }
    }

    public override void SetModificationProperties(object targetObject)
    {
        if (!SyncProjectionScope.IsProjected(targetObject))
        {
            base.SetModificationProperties(targetObject);
        }
    }

    public override void SetDeletionProperties(object targetObject)
    {
        if (!SyncProjectionScope.IsProjected(targetObject))
        {
            base.SetDeletionProperties(targetObject);
        }
    }

    public override void IncrementEntityVersionProperty(object targetObject)
    {
        if (!SyncProjectionScope.IsProjected(targetObject))
        {
            base.IncrementEntityVersionProperty(targetObject);
        }
    }

    protected override void SetCreationTime(object targetObject)
    {
        var operationTime = OperationTime.Current;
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
