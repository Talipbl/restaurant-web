namespace Restaurant.Shared.Dtos
{
    /// <summary>
    /// İlk parola belirleme. Mevcut parola SORULMAZ: kullanıcının bileceği bir
    /// parola henüz yok, yetki davet linkiyle açılmış kısıtlı oturumdan geliyor.
    /// </summary>
    public class SetOnboardingPasswordDto
    {
        public string NewPassword { get; set; } = string.Empty;
    }
}
