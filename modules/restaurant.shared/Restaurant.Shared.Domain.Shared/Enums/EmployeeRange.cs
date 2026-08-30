namespace Restaurant.Shared.Enums
{
    /// <summary>
    /// bkz. REST-271 - personel sayısı aralığı. Kesin sayı yerine aralık soruluyor: kesin sayı
    /// hem sürekli değişir hem de kullanıcı için cevaplaması zor bir sorudur.
    /// </summary>
    public enum EmployeeRange
    {
        UpToFive = 1,
        SixToTen = 2,
        ElevenToTwentyFive = 3,
        TwentySixToFifty = 4,
        MoreThanFifty = 5
    }
}
