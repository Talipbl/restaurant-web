using Restaurant.Shared.Features;
using System.Collections.Generic;
using System.Threading.Tasks;
using Volo.Abp.Features;

namespace Restaurant.Shared.Tests.Fakes
{
    /// <summary>
    /// Bu test host'unda tam ABP Feature Management modülü yüklü değil
    /// (<c>Restaurant.Inventory.Tests.Fakes.FakeFeatureChecker</c> ile aynı gerekçe). Singleton
    /// olduğundan testler kapattığı feature'ı finally içinde geri açmalı.
    /// Tek string sözlük hem toggle (SetEnabled) hem sayısal KOTA (SetQuota) feature'larını taşır.
    /// Bilinmeyen toggle için varsayılan "true", bilinmeyen QuotaFeatures.* için "-1" (sınırsız,
    /// QuotaFeatureDefinitionProvider'ın varsayılanı); yoksa kota testi olmayan testler "true"yu sayı
    /// olarak ayrıştıramayıp patlardı (HostBypassFeatureChecker'da da aynı kural).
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
