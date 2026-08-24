namespace Restaurant.Shared.Dtos
{
    /// <summary>bkz. REST-230 - PIN'i olmayan kullanıcının zorunlu kurulum ekranına yönlendirilmesi için kullanılır.</summary>
    public class PinStatusDto
    {
        public bool HasPin { get; set; }
    }
}
