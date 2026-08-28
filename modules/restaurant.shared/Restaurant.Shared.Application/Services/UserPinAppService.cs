using System.Threading.Tasks;
using Restaurant.Shared.Dtos;
using Volo.Abp.Users;

namespace Restaurant.Shared.Security
{
    /// <summary>bkz. REST-230 - IUserPinAppService implementasyonu, her zaman CurrentUser üzerinde çalışır.</summary>
    public class UserPinAppService : AppService, IUserPinAppService
    {
        private readonly UserPinManager _userPinManager;

        public UserPinAppService(UserPinManager userPinManager)
        {
            _userPinManager = userPinManager;
        }

        public async Task<PinStatusDto> GetStatusAsync()
        {
            return new PinStatusDto
            {
                HasPin = await _userPinManager.HasPinAsync(CurrentUser.GetId())
            };
        }

        public async Task SetInitialPinAsync(SetInitialPinDto input)
        {
            await _userPinManager.SetInitialPinAsync(CurrentUser.GetId(), input.Pin);
        }

        public async Task ChangePinAsync(ChangePinDto input)
        {
            await _userPinManager.ChangePinAsync(CurrentUser.GetId(), input.CurrentPin, input.NewPin);
        }

        public async Task ResetPinAsync(SetInitialPinDto input)
        {
            await _userPinManager.ResetPinAsync(CurrentUser.GetId(), input.Pin);
        }
    }
}
