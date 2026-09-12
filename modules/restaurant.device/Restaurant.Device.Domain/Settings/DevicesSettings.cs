namespace Restaurant.Devices
{
    public static class DevicesSettings
    {
        public const string GroupName = "Devices";

        /// <summary>
        /// bkz. REST-319 - kutunun <c>Active</c> olabilmesi için başlangıç aktarımının
        /// (BranchBootstrapPackage) tamamlanıp doğrulanmış olması şart mı.
        ///
        /// <para>
        /// <b>Varsayılan kapalıdır</b> ve bu bilinçlidir: bayrak açıldığında enrollment artık
        /// kutuyu <c>Active</c> yapmaz, <c>Enrolled</c>'da bırakır. Bootstrap hattı (REST-319
        /// Faz 3–5) sahada çalışır hâle gelmeden bayrağı açmak, provizyonlanan her kutuyu
        /// aktive edilemez hâlde bırakırdı. Backfill ve pilot doğrulamasından sonra yeni
        /// kurulumlarda zorunlu hâle getirilecektir.
        /// </para>
        ///
        /// <para>
        /// Ayar KUTUNUN AKTİVASYON ANINDA değil, enrollment anında okunur; yani bayrak açıldıktan
        /// sonra provizyonlanan kutular bootstrap'a tabi olur, hâlihazırda <c>Active</c> olanlar
        /// olduğu gibi kalır.
        /// </para>
        /// </summary>
        public const string RequireBootstrapBeforeActivation =
            GroupName + ".RequireBootstrapBeforeActivation";
    }
}
