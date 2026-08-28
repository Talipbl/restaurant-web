using System;
using System.Threading.Tasks;
using Restaurant.Shared.Entities;
using Restaurant.Shared.Security;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Xunit;

namespace Restaurant.Shared.Tests.DomainServices;

/// <summary>bkz. REST-230 - PIN hash'leme/doğrulama/değiştirme akışları.</summary>
public class UserPinManager_Tests : SharedIntegrationTestBase
{
    private readonly UserPinManager _manager;
    private readonly IRepository<UserPin, Guid> _repository;

    public UserPinManager_Tests()
    {
        _manager = GetRequiredService<UserPinManager>();
        _repository = GetRequiredService<IRepository<UserPin, Guid>>();
    }

    [Fact]
    public async Task SetInitialPinAsync_Should_Store_A_Hash_Not_The_Plain_Pin()
    {
        var userId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            await _manager.SetInitialPinAsync(userId, "1234");
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var userPin = await _repository.GetAsync(userId);

            userPin.PinHash.ShouldNotBe("1234");
            userPin.PinHash.ShouldNotBeNullOrEmpty();
            userPin.UserId.ShouldBe(userId);
            userPin.PinSetAt.ShouldNotBe(default);
        });
    }

    [Fact]
    public async Task SetInitialPinAsync_Should_Throw_When_A_Pin_Already_Exists()
    {
        var userId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            await _manager.SetInitialPinAsync(userId, "1234");
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _manager.SetInitialPinAsync(userId, "5678");
            });

            exception.Code.ShouldBe("Shared:UserPin:AlreadySet");
        });
    }

    [Theory]
    [InlineData("123")]
    [InlineData("12345")]
    [InlineData("abcd")]
    [InlineData("")]
    public async Task SetInitialPinAsync_Should_Reject_Non_Four_Digit_Pins(string invalidPin)
    {
        var userId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _manager.SetInitialPinAsync(userId, invalidPin);
            });

            exception.Code.ShouldBe("Shared:UserPin:InvalidFormat");
        });
    }

    [Fact]
    public async Task ChangePinAsync_Should_Update_Hash_When_Current_Pin_Is_Correct()
    {
        var userId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            await _manager.SetInitialPinAsync(userId, "1234");
        });

        await WithUnitOfWorkAsync(async () =>
        {
            await _manager.ChangePinAsync(userId, "1234", "5678");
        });

        await WithUnitOfWorkAsync(async () =>
        {
            (await _manager.VerifyPinAsync(userId, "5678")).ShouldBeTrue();
            (await _manager.VerifyPinAsync(userId, "1234")).ShouldBeFalse();
        });
    }

    [Fact]
    public async Task ChangePinAsync_Should_Throw_When_Current_Pin_Is_Wrong_And_Not_Change_The_Stored_Pin()
    {
        var userId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            await _manager.SetInitialPinAsync(userId, "1234");
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _manager.ChangePinAsync(userId, "0000", "5678");
            });

            exception.Code.ShouldBe("Shared:UserPin:InvalidCurrent");
        });

        await WithUnitOfWorkAsync(async () =>
        {
            (await _manager.VerifyPinAsync(userId, "1234")).ShouldBeTrue();
        });
    }

    [Fact]
    public async Task ChangePinAsync_Should_Throw_When_User_Has_No_Pin_Yet()
    {
        var userId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _manager.ChangePinAsync(userId, "1234", "5678");
            });

            exception.Code.ShouldBe("Shared:UserPin:NotSet");
        });
    }

    [Fact]
    public async Task VerifyPinAsync_Should_Return_False_For_User_Without_A_Pin()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var isValid = await _manager.VerifyPinAsync(Guid.NewGuid(), "1234");

            isValid.ShouldBeFalse();
        });
    }

    [Fact]
    public async Task VerifyPinAsync_Should_Track_Failed_Attempts_And_Reset_On_Success()
    {
        var userId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            await _manager.SetInitialPinAsync(userId, "1234");
        });

        await WithUnitOfWorkAsync(async () =>
        {
            (await _manager.VerifyPinAsync(userId, "0000")).ShouldBeFalse();
            (await _manager.VerifyPinAsync(userId, "9999")).ShouldBeFalse();
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var userPin = await _repository.GetAsync(userId);
            userPin.FailedAttemptCount.ShouldBe(2);
            userPin.LastFailedAttemptAt.ShouldNotBeNull();
        });

        await WithUnitOfWorkAsync(async () =>
        {
            (await _manager.VerifyPinAsync(userId, "1234")).ShouldBeTrue();
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var userPin = await _repository.GetAsync(userId);
            userPin.FailedAttemptCount.ShouldBe(0);
            userPin.LastFailedAttemptAt.ShouldBeNull();
        });
    }

    /// <summary>bkz. REST-233 - "PIN'imi unuttum" akışı: mevcut PIN bilinmeden yeni PIN belirlenebilir.</summary>
    [Fact]
    public async Task ResetPinAsync_Should_Overwrite_An_Existing_Pin_Without_Knowing_The_Current_One()
    {
        var userId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            await _manager.SetInitialPinAsync(userId, "1234");
        });

        await WithUnitOfWorkAsync(async () =>
        {
            await _manager.ResetPinAsync(userId, "9999");
        });

        await WithUnitOfWorkAsync(async () =>
        {
            (await _manager.VerifyPinAsync(userId, "9999")).ShouldBeTrue();
            (await _manager.VerifyPinAsync(userId, "1234")).ShouldBeFalse();
        });
    }

    [Fact]
    public async Task ResetPinAsync_Should_Work_Even_When_No_Pin_Existed_Yet()
    {
        var userId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            await _manager.ResetPinAsync(userId, "4321");

            (await _manager.HasPinAsync(userId)).ShouldBeTrue();
            (await _manager.VerifyPinAsync(userId, "4321")).ShouldBeTrue();
        });
    }

    [Fact]
    public async Task ResetPinAsync_Should_Reject_Non_Four_Digit_Pins()
    {
        var userId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _manager.ResetPinAsync(userId, "12");
            });

            exception.Code.ShouldBe("Shared:UserPin:InvalidFormat");
        });
    }

    [Fact]
    public async Task HasPinAsync_Should_Reflect_Whether_A_Pin_Was_Set()
    {
        var userId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            (await _manager.HasPinAsync(userId)).ShouldBeFalse();

            await _manager.SetInitialPinAsync(userId, "1234");

            (await _manager.HasPinAsync(userId)).ShouldBeTrue();
        });
    }
}
