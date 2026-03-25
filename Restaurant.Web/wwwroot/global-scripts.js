/* Your Global Scripts */

document.getElementById("ouSelect").addEventListener("change", function () {
    localStorage.setItem("selectedOrganizationUnitId", this.value || "");
    window.location.reload(); // Sayfayı yenile
});

(function () {
    function getOuId() {
        return localStorage.getItem("selectedOrganizationUnitId");
    }

    // abp.ajax kullanıyorsanız:
    abp.ajaxSetup({
        beforeSend: function (xhr) {
            var ouId = getOuId();
            if (ouId) {
                xhr.setRequestHeader("X-OrganizationUnitId", ouId);
            }
        }
    });
})();