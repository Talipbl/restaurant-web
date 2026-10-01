namespace Restaurant.Shared.Dtos
{
    /// <summary>Yetkili kişi bölümü. Telefon E.164'e normalize edilerek saklanır.</summary>
    public class UpdateTenantProfileContactDto
    {
        public string? FullName { get; set; }

        public string? Title { get; set; }

        public string? Email { get; set; }

        public string? Phone { get; set; }
    }
}
