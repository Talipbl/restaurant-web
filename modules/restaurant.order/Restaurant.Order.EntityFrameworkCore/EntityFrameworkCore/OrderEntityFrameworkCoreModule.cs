using Microsoft.Extensions.DependencyInjection;
using Restaurant.Order.Domain;
using Restaurant.Order.EntityFrameworkCore.Repositories;
using Restaurant.Order.Entities;
using Restaurant.Shared.EntityFrameworkCore;
using System;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Domain.Repositories.EntityFrameworkCore;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.EntityFrameworkCore.SqlServer;
using Volo.Abp.Modularity;
using OrderEntity = Restaurant.Order.Entities.Order;

namespace Restaurant.Order.EntityFrameworkCore;

[DependsOn(
    typeof(OrderDomainModule),
    typeof(AbpEntityFrameworkCoreSqlServerModule),
    typeof(SharedEntityFrameworkCoreModule)
)]
public class OrderEntityFrameworkCoreModule : AbpModule
{
    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        context.Services.AddAbpDbContext<OrderDbContext>(options =>
        {
            options.AddDefaultRepositories(includeAllEntities: true);
            options.AddRepository<OrderEntity, EfCoreOrderRepository>();
            options.AddRepository<Table, EfCoreTableRepository>();
        });

        // bkz. REST-217 - Payment artık [Owned] değil ama bağımsız aggregate root da DEĞİL (bkz.
        // Payment sınıf üstü açıklaması); IOrderDbContext'te BİLİNÇLİ olarak DbSet<Payment> YOK, bu
        // yüzden AddDefaultRepositories(includeAllEntities:true) onu OTOMATİK keşfedip yazılabilir
        // IRepository<Payment, Guid> kaydetmiyor - buradaki TEK kayıt, salt-okunur arayüze
        // BAĞLANMIŞ standart ABP EfCoreRepository'sidir. Yazılabilir IRepository<Payment, Guid>
        // HİÇBİR YERDE kaydedilmemeli/enjekte edilmemeli - tek yazma yolu Order.AddPayment'tır.
        context.Services.AddTransient<IReadOnlyRepository<Payment, Guid>, EfCoreRepository<OrderDbContext, Payment, Guid>>();

        Configure<AbpDbContextOptions>(options =>
        {
            options.Configure<OrderDbContext>(dbContext =>
            {
                dbContext.UseSqlServer();
            });
        });
    }
}
