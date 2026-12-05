using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Restaurant.Inventory.EntityFrameworkCore;
using Restaurant.Order.EntityFrameworkCore;
using Restaurant.Shared.EntityFrameworkCore;
using Volo.Abp.DependencyInjection;
using Volo.Abp.EntityFrameworkCore;

namespace Restaurant.Sync.Tests.Events.Equality;

/// <summary>
/// Eşitlik testinin bulut tarafı: test host'unun veritabanından ayrı, bellek içi bir SQLite
/// veritabanı. Yukarı akan aggregate'lerin modül bağlamları burada kurulur. Yabancı anahtar
/// zorlaması test host'unun veritabanında olduğu gibi kapalıdır: test projeksiyonun alan alan
/// sadakatini ölçer; bağlı kayıt kontrolü projektörün kendisindedir.
/// </summary>
public sealed class CloudDatabase : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly IAbpLazyServiceProvider _services;
    private readonly List<DbContext> _contexts = new();

    public CloudDatabase(IAbpLazyServiceProvider services)
    {
        _services = services;
        _connection = new SqliteConnection("Data Source=:memory:;Foreign Keys=False");
        _connection.Open();

        using (var command = _connection.CreateCommand())
        {
            command.CommandText = "PRAGMA foreign_keys = OFF;";
            command.ExecuteNonQuery();
        }

        foreach (var context in new DbContext[] { Order(), Shared(), Inventory() })
        {
            context.GetService<IRelationalDatabaseCreator>().CreateTables();
            _contexts.Add(context);
        }
    }

    /// <summary>Aggregate tipini tanıyan bulut bağlamı.</summary>
    public DbContext For(Type aggregateType) =>
        _contexts.First(x => x.Model.FindEntityType(aggregateType) != null);

    public void Dispose()
    {
        foreach (var context in _contexts)
        {
            context.Dispose();
        }

        _connection.Dispose();
    }

    private OrderDbContext Order() =>
        Attach(new OrderDbContext(new DbContextOptionsBuilder<OrderDbContext>().UseSqlite(_connection).Options));

    private SharedDbContext Shared() =>
        Attach(new SharedDbContext(new DbContextOptionsBuilder<SharedDbContext>().UseSqlite(_connection).Options));

    private InventoryDbContext Inventory() =>
        Attach(new InventoryDbContext(new DbContextOptionsBuilder<InventoryDbContext>().UseSqlite(_connection).Options));

    /// <summary>
    /// Bağlam ABP servislerini (denetim alanı yazıcısı, veri filtreleri, kiracı) test host'undan alır;
    /// projeksiyondaki denetim kuralı böylece gerçek yazıcıdan geçer.
    /// </summary>
    private TContext Attach<TContext>(TContext context) where TContext : AbpDbContext<TContext>
    {
        context.LazyServiceProvider = _services;
        return context;
    }
}
