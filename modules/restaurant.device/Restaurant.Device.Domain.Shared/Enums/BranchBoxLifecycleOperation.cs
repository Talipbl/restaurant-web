namespace Restaurant.Devices.Enums
{
    /// <summary>
    /// bkz. REST-321 - şubenin yazma otoritesini değiştiren operasyonlar. Denetim izi bu kümeyi
    /// kaydeder; <b>reddedilen denemeler de</b> (kabul kriteri 8).
    ///
    /// <para>
    /// Kutunun normal yaşam döngüsü (enrollment, bootstrap, heartbeat) BİLİNÇLİ olarak burada
    /// değil: onlar kutu kaydının kendi alanlarından zaten okunuyor ve her heartbeat'i denetim
    /// tablosuna yazmak tabloyu kullanılamaz hâle getirirdi. Buradaki küme "şubenin sahibi
    /// değişti mi" sorusunun izidir.
    /// </para>
    /// </summary>
    public enum BranchBoxLifecycleOperation
    {
        /// <summary>Yazma otoritesi kutuya devredildi.</summary>
        Activate = 1,

        /// <summary>Hazırlanmış ama tamamlanmamış geçiş iptal edildi; şube yeniden satabilir.</summary>
        AbortCutover = 2,

        /// <summary>Aktive edilmemiş kutunun kimliği iptal edildi.</summary>
        Revoke = 3,

        /// <summary>Aktif kutunun kimliği acil yoldan iptal edildi; şube kurtarma bekler.</summary>
        EmergencyRevoke = 4,

        /// <summary>Kurtarma tamamlandı; şubenin bulut yazması yeniden açıldı.</summary>
        CompleteRecovery = 5
    }
}
