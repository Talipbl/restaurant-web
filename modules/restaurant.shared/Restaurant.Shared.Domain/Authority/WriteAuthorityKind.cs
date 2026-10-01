namespace Restaurant.Shared.Authority;

/// <summary>
/// Bir mutasyonun hangi veri otoritesi adına yürütüldüğünü belirtir. Bu değer host türü değildir:
/// bulut host'u, şubeden gelen bir komutu replay ederken <see cref="Branch"/> bağlamına geçer.
/// </summary>
public enum WriteAuthorityKind
{
    Cloud = 0,
    Branch = 1
}
