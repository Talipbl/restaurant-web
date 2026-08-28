using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Volo.Abp.Features;

namespace Restaurant.Inventory.Tests.Fakes
{
    /// <summary>
    /// bkz. REST-259/REST-260 - bu test host'unda tam ABP Feature Management modülü (DB destekli)
    /// yüklü değil, bu yüzden gerçek IFeatureChecker her zaman FeatureDefinitionProvider'daki
    /// defaultValue'yu (true) döner ve testlerden değiştirilemez. Diğer Fake'lerle (FakeOrderAppService
    /// vb.) AYNI desen: varsayılan olarak her feature etkin, testler SetEnabled ile geçici olarak
    /// kapatabilir. Singleton olarak kaydedildiğinden testler kapattığı feature'ı finally içinde
    /// mutlaka geri açmalı (aksi halde aynı test host'unu paylaşan diğer testlere sızar).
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
