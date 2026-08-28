using Restaurant.Shared.Features;
using System.Collections.Generic;
using System.Threading.Tasks;
using Volo.Abp.Features;

namespace Restaurant.Products.Tests.Fakes
{
    /// <summary>
    /// bkz. Restaurant.Shared.Tests.Fakes.FakeFeatureChecker İLE AYNI gerekçe/tasarım - bu test
    /// host'unda tam ABP Feature Management modülü yüklü değil. bkz. REST-265 -
    /// ProductsAppService.CreateAsync artık FeatureChecker.GetAsync&lt;int&gt; (ürün kotası)
    /// çağırdığından, bu Fake OLMADAN Product.Tests'teki TÜM ürün oluşturma testleri patlardı.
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
