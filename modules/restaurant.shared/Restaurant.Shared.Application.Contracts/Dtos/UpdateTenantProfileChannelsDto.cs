namespace Restaurant.Shared.Dtos
{
    /// <summary>İletişim kanalları bölümü.</summary>
    public class UpdateTenantProfileChannelsDto
    {
        public string? Website { get; set; }

        /// <summary>'@' ile de gönderilebilir; başındaki '@' atılarak saklanır.</summary>
        public string? InstagramHandle { get; set; }
    }
}
