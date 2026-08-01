using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Restaurant.Order.EntityFrameworkCore;
using Restaurant.Order.Services;
using Restaurant.Shared.Data;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Identity;
using Volo.Abp.Uow;
using Xunit;
using OrderSequenceEntity = Restaurant.Order.Entities.OrderSequence;

namespace Restaurant.Order.Tests.DomainServices;

/// <summary>
/// OrderManager.GenerateOrderNumberAsync'in şube+gün bazlı benzersiz numara üretimini ve
/// eşzamanlılık koruması (retry-on-conflict) davranışını doğruluyor. InventoryManager_Tests'teki
/// aynı teknik: test host'u tek bağlantılı SQLite kullandığından gerçek iki thread'i yarıştırmak
/// mümkün değil, bu yüzden çakışma SavingChanges kancasıyla deterministik olarak simüle ediliyor.
/// </summary>
public class OrderManager_Tests : OrderIntegrationTestBase
{
    private readonly OrderManager _orderManager;
    private readonly IRepository<OrganizationUnit, Guid> _organizationUnitRepository;
    private readonly IDbContextProvider<OrderDbContext> _dbContextProvider;
    private readonly IUnitOfWorkManager _unitOfWorkManager;

    public OrderManager_Tests()
    {
        _orderManager = GetRequiredService<OrderManager>();
        _organizationUnitRepository = GetRequiredService<IRepository<OrganizationUnit, Guid>>();
        _dbContextProvider = GetRequiredService<IDbContextProvider<OrderDbContext>>();
        _unitOfWorkManager = GetRequiredService<IUnitOfWorkManager>();
    }

    private async Task<OrderDbContext> GetDbContextAsync()
    {
        return await _dbContextProvider.GetDbContextAsync();
    }

    private async Task<OrganizationUnit> CreateBranchAsync(string code = "00001")
    {
        var branch = new OrganizationUnit(Guid.NewGuid(), "Test Branch");
        typeof(OrganizationUnit).GetProperty(nameof(OrganizationUnit.Code))!.SetValue(branch, code);
        return await _organizationUnitRepository.InsertAsync(branch, autoSave: true);
    }

    [Fact]
    public async Task Should_Generate_Order_Number_With_BranchCode_Date_And_Sequence()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync("00007");

            var orderNumber = await _orderManager.GenerateOrderNumberAsync(branch.Id);

            orderNumber.ShouldBe($"00007-{DateTime.Now:yyyyMMdd}-0001");
        });
    }

    [Fact]
    public async Task Should_Generate_Sequential_Numbers_For_Same_Branch_And_Day()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync();

            var first = await _orderManager.GenerateOrderNumberAsync(branch.Id);
            var second = await _orderManager.GenerateOrderNumberAsync(branch.Id);
            var third = await _orderManager.GenerateOrderNumberAsync(branch.Id);

            first.ShouldEndWith("-0001");
            second.ShouldEndWith("-0002");
            third.ShouldEndWith("-0003");
        });
    }

    [Fact]
    public async Task Should_Generate_Independent_Sequences_For_Different_Branches()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branchA = await CreateBranchAsync("00001");
            var branchB = await CreateBranchAsync("00002");

            var a1 = await _orderManager.GenerateOrderNumberAsync(branchA.Id);
            var b1 = await _orderManager.GenerateOrderNumberAsync(branchB.Id);
            var a2 = await _orderManager.GenerateOrderNumberAsync(branchA.Id);

            a1.ShouldEndWith("-0001");
            b1.ShouldEndWith("-0001");
            a2.ShouldEndWith("-0002");
        });
    }

    [Fact]
    public async Task CreateOrderAsync_Should_Assign_Generated_Number_To_Order()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync();

            var order = await _orderManager.CreateOrderAsync(branch.Id);

            order.OrganizationUnitId.ShouldBe(branch.Id);
            order.OrderNumber.ShouldEndWith("-0001");
        });
    }

    #region Eşzamanlılık koruması

    /// <summary>
    /// Günün ilk siparişi zaten üretilmiş (sayaç satırı var) durumda, o satırın eşzamanlı
    /// UPDATE'i (ConcurrencyStamp uyuşmazlığı) simüle ediliyor - OrderManager bunu yakalayıp
    /// taze veriyle yeniden denemeli ve sonuçta doğru (çakışmasız) bir numara üretmeli.
    /// </summary>
    [Fact]
    public async Task Should_Retry_And_Succeed_When_Sequence_Update_Conflicts()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync();

            // Günün ilk sayaç satırını oluştur (bu çağrı insert yapar, update değil).
            await _orderManager.GenerateOrderNumberAsync(branch.Id);

            var dbContext = await GetDbContextAsync();

            void StaleOnce(object? sender, SavingChangesEventArgs args)
            {
                dbContext.SavingChanges -= StaleOnce;
                var entry = dbContext.ChangeTracker.Entries<OrderSequenceEntity>()
                    .FirstOrDefault(e => e.State == EntityState.Modified);
                if (entry != null)
                {
                    entry.OriginalValues["ConcurrencyStamp"] = Guid.NewGuid().ToString();
                }
            }

            dbContext.SavingChanges += StaleOnce;

            // İkinci numara isteği bir UPDATE tetikler; ilk deneme AbpDbConcurrencyException'a
            // çarpacak, OrderManager entry'yi taze veriyle yeniden yükleyip ikinci denemede
            // (kanca zaten kendini abone iptal etti) baştan başlayacak.
            var second = await _orderManager.GenerateOrderNumberAsync(branch.Id);

            second.ShouldEndWith("-0002");
        });
    }

    /// <summary>
    /// Retry sınırı (3 deneme) tükendiğinde çıplak AbpDbConcurrencyException yerine temiz bir
    /// BusinessException(OrderNumberConcurrencyConflict) fırlatılmalı.
    /// </summary>
    [Fact]
    public async Task Should_Throw_BusinessException_When_Update_Retries_Exhausted()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync();
            await _orderManager.GenerateOrderNumberAsync(branch.Id);

            var dbContext = await GetDbContextAsync();

            void KeepStale(object? sender, SavingChangesEventArgs args)
            {
                var entry = dbContext.ChangeTracker.Entries<OrderSequenceEntity>()
                    .FirstOrDefault(e => e.State == EntityState.Modified);
                if (entry != null)
                {
                    entry.OriginalValues["ConcurrencyStamp"] = Guid.NewGuid().ToString();
                }
            }

            dbContext.SavingChanges += KeepStale;
            try
            {
                var exception = await Record.ExceptionAsync(async () =>
                    await _orderManager.GenerateOrderNumberAsync(branch.Id));

                exception.ShouldNotBeNull();
                exception.ShouldBeOfType<BusinessException>();
                ((BusinessException)exception).Code.ShouldBe(OrderErrorCodes.OrderNumberConcurrencyConflict);
            }
            finally
            {
                dbContext.SavingChanges -= KeepStale;

                var trackedEntry = dbContext.ChangeTracker.Entries<OrderSequenceEntity>()
                    .FirstOrDefault(e => e.State == EntityState.Modified);
                if (trackedEntry != null)
                {
                    await trackedEntry.ReloadAsync();
                }
            }
        });
    }

    /// <summary>
    /// Şubenin GÜNÜN İLK siparişi için henüz sayaç satırı yokken iki eşzamanlı istek geldiğinde
    /// (ör. iki garson aynı anda ilk siparişi açtığında), her ikisi de "satır yok" görüp INSERT
    /// dener - biri unique index'e (OrganizationUnitId, SequenceDate) çarpar. Burada "diğer
    /// işlem"in INSERT'i, kendi SavingChanges kancamızın İÇİNDE, aynı bağlantıyı paylaşan ayrı bir
    /// DbContext üzerinden gerçekten commit edilerek simüle ediliyor - bu yüzden bizim insert'imiz
    /// GERÇEKTEN unique constraint violation'a çarpar (DbUpdateException, concurrency değil).
    /// OrderManager bunu yakalayıp entry'yi detach edip yeniden denemeli; ikinci denemede sayaç
    /// satırının artık var olduğunu görüp UPDATE'e geçmeli.
    /// </summary>
    [Fact]
    public async Task Should_Retry_And_Succeed_When_First_Order_Of_Day_Inserts_Race()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync();
            var dbContext = await GetDbContextAsync();
            var today = DateTime.Now.Date;

            void InsertCompetingSequenceOnce(object? sender, SavingChangesEventArgs args)
            {
                dbContext.SavingChanges -= InsertCompetingSequenceOnce;

                var options = new DbContextOptionsBuilder<OrderDbContext>()
                    .UseSqlite(dbContext.Database.GetDbConnection())
                    .Options;

                using var competingContext = new OrderDbContext(options);
                competingContext.Database.AutoTransactionBehavior = AutoTransactionBehavior.Never;
                competingContext.OrderSequences.Add(new OrderSequenceEntity(Guid.NewGuid(), branch.Id, today));
                competingContext.SaveChanges();
            }

            dbContext.SavingChanges += InsertCompetingSequenceOnce;

            var orderNumber = await _orderManager.GenerateOrderNumberAsync(branch.Id);

            // "Diğer işlem" zaten 0001'i almış oldu; bizim retry'ımız sayaç satırının var
            // olduğunu görüp UPDATE ile 0002 üretmeli - çakışma olmadan, numara tekrar etmeden.
            orderNumber.ShouldEndWith("-0002");
        });
    }

    #endregion
}
