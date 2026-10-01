namespace Restaurant.Shared.Dtos
{
    /// <summary>PIN'i olmayan kullanıcının zorunlu kurulum ekranına yönlendirilmesi için kullanılır.</summary>
    public class PinStatusDto
    {
        public bool HasPin { get; set; }
    }
}
