using System.Linq;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Conventions;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Restaurant.Shared.EntityFrameworkCore;
using Restaurant.Shared.Sync;
using Shouldly;
using Xunit;

namespace Restaurant.Sync.Tests.Events;

/// <summary>
/// Varsayılan işareti veritabanı şemasını değiştirmez ve değeri modelden okunabilir bırakır.
/// </summary>
public class SyncDefaultMarker_Tests
{
    private static IRelationalModel DesignRelationalModel(SyncEventTestVariant variant)
    {
        using var context = SyncEventTestDbContext.Create(variant);

        return context.GetService<IDesignTimeModel>().Model.GetRelationalModel();
    }

    [Fact]
    public void Marking_a_property_should_not_produce_a_migration_difference()
    {
        using var context = SyncEventTestDbContext.Create();
        var differ = context.GetService<IMigrationsModelDiffer>();

        var operations = differ.GetDifferences(
            DesignRelationalModel(SyncEventTestVariant.Unmarked),
            DesignRelationalModel(SyncEventTestVariant.Marked));

        operations.ShouldBeEmpty();
    }

    [Fact]
    public void The_design_time_model_should_not_carry_the_marker_as_a_regular_annotation()
    {
        using var context = SyncEventTestDbContext.Create();
        var model = context.GetService<IDesignTimeModel>().Model;

        // Normal annotation migration snapshot'ına yazılır; enum değeri snapshot'ı derlenemez yapar.
        var annotated = model.GetEntityTypes()
            .SelectMany(e => e.GetProperties())
            .Where(p => p.FindAnnotation(SyncDefaultAnnotation.Name) != null)
            .ToList();

        annotated.ShouldBeEmpty();
    }

    [Fact]
    public void A_marked_column_should_have_no_database_default()
    {
        var relationalModel = DesignRelationalModel(SyncEventTestVariant.Marked);

        var columns = relationalModel.Tables
            .SelectMany(t => t.Columns)
            .Where(c => c.Name is "Price" or "Status" or "Discount" or "Quantity")
            .ToList();

        columns.Count.ShouldBe(4);

        foreach (var column in columns)
        {
            column.DefaultValue.ShouldBeNull(column.Name);
            column.DefaultValueSql.ShouldBeNull(column.Name);
        }
    }

    [Fact]
    public void The_marker_value_should_be_readable_from_the_model_with_its_type()
    {
        using var context = SyncEventTestDbContext.Create();
        var root = context.Model.FindEntityType(typeof(SyncEventTestRoot))!;
        var item = context.Model.FindEntityType(typeof(SyncEventTestItem))!;

        root.FindProperty(nameof(SyncEventTestRoot.Price))!
            .FindRuntimeAnnotationValue(SyncDefaultAnnotation.Name).ShouldBe(7.5m);
        root.FindProperty(nameof(SyncEventTestRoot.Status))!
            .FindRuntimeAnnotationValue(SyncDefaultAnnotation.Name).ShouldBe(SyncEventTestStatus.Closed);
        root.FindProperty(nameof(SyncEventTestRoot.Discount))!
            .FindRuntimeAnnotationValue(SyncDefaultAnnotation.Name).ShouldBe(5m);
        item.FindProperty(nameof(SyncEventTestItem.Quantity))!
            .FindRuntimeAnnotationValue(SyncDefaultAnnotation.Name).ShouldBe(1m);

        root.FindProperty(nameof(SyncEventTestRoot.Code))!
            .FindRuntimeAnnotationValue(SyncDefaultAnnotation.Name).ShouldBeNull();
    }

    [Fact]
    public void The_shared_context_base_should_register_the_convention()
    {
        var conventions = new ConventionSet();
        var builder = new ModelConfigurationBuilder(conventions, new ServiceCollection().BuildServiceProvider());

        ConventionRegistrationProbe.Run(builder);

        conventions.ModelFinalizingConventions.OfType<SyncDefaultConvention>().Count().ShouldBe(1);
        conventions.ModelFinalizedConventions.OfType<SyncDefaultConvention>().Count().ShouldBe(1);
    }

    private sealed class ConventionRegistrationProbe(DbContextOptions<ConventionRegistrationProbe> options)
        : OrganizationUnitFilteredDbContext<ConventionRegistrationProbe>(options)
    {
        public static void Run(ModelConfigurationBuilder builder)
        {
            using var probe = new ConventionRegistrationProbe(new DbContextOptions<ConventionRegistrationProbe>());
            probe.ConfigureConventions(builder);
        }
    }
}
