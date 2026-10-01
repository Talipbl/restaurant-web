using Restaurant.Shared.Features;
using System.Collections.Generic;
using System.Threading.Tasks;
using Volo.Abp.Features;

namespace Restaurant.Shared.Tests.Fakes
{
    /// <summary>
    /// bkz. Restaurant.Inventory.Tests.Fakes.FakeFeatureChecker İLE AYNI gerekçe - bu test host'unda
    /// tam ABP Feature Management modülü yüklü değil. Singleton olduğundan testler kapattığı
    /// feature'ı finally içinde mutlaka geri açmalı.
    /// bkz. REST-265 - önceden yalnızca boolean toggle feature'ları (SetEnabled) destekliyordu;
    /// artık TEK bir string sözlükle hem toggle hem sayısal KOTA feature'larını (SetQuota) destekler.
    /// Bilinmeyen bir toggle feature'ı için varsayılan "true" (mevcut testlerin çoğu davranışını
    /// korur), bilinmeyen bir QuotaFeatures.* için varsayılan "-1" (sınırsız, gerçek
    /// QuotaFeatureDefinitionProvider'ın declared defaultValue'suyla AYNI) - aksi halde kota
    /// testlerine hiç değinmeyen mevcut testler "true" sayısal ayrıştırma hatasıyla PATLARDI
    /// (bkz. HostBypassFeatureChecker'daki AYNI REST-265 düzeltmesi).
    /// </summary>
    public class FakeFeatureChecker : IFeatureChecker
    {
        private readonly Dictionary<string, string> _overrides = new();

        public void SetEnabled(string name, bool enabled)
        {
            _overrides[name] = enabled ? "true" : "false";
        }

        public void SetQuota(string name, int value)
        {
            _overrides[name] = value.ToString();
        }

        public Task<string?> GetOrNullAsync(string name)
        {
            if (_overrides.TryGetValue(name, out var value))
            {
                return Task.FromResult<string?>(value);
            }

            return Task.FromResult<string?>(name.StartsWith(QuotaFeatures.GroupName) ? "-1" : "true");
        }

        public async Task<bool> IsEnabledAsync(string name)
        {
            var value = await GetOrNullAsync(name);
            return value != "false";
        }
    }
}
