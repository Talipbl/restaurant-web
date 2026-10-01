using System.Collections.Generic;
using System.Threading.Tasks;
using Volo.Abp.Features;

namespace Restaurant.Recipes.Tests.Fakes
{
    /// <summary>
    /// bkz. Restaurant.Inventory.Tests.Fakes.FakeFeatureChecker İLE AYNI gerekçe - bu test host'unda
    /// tam ABP Feature Management modülü yüklü değil. Singleton olduğundan testler kapattığı
    /// feature'ı finally içinde mutlaka geri açmalı.
    /// </summary>
    public class FakeFeatureChecker : IFeatureChecker
    {
        private readonly Dictionary<string, bool> _overrides = new();

        public void SetEnabled(string name, bool enabled)
        {
            _overrides[name] = enabled;
        }

        public Task<string?> GetOrNullAsync(string name)
        {
            var enabled = !_overrides.TryGetValue(name, out var value) || value;
            return Task.FromResult<string?>(enabled ? "true" : "false");
        }

        public Task<bool> IsEnabledAsync(string name)
        {
            var enabled = !_overrides.TryGetValue(name, out var value) || value;
            return Task.FromResult(enabled);
        }
    }
}
