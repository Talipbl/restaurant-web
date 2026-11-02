using Restaurant.Sync.Bootstrap;
using Restaurant.Sync.Bootstrap.Payloads;
using Shouldly;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Volo.Abp;
using Xunit;

namespace Restaurant.Sync.Tests.Bootstrap;

/// <summary>
/// Kök grup akışının tel biçimi: yazılan gruplar aynı sırayla ve aynı değerlerle geri okunur,
/// çözülemeyen satır bozuk içerik sayılır.
/// </summary>
public class BootstrapRootGroupStream_Tests
{
    [Fact]
    public async Task Should_Read_Back_Groups_In_Written_Order_With_Attached_Rows()
    {
        var first = Group("Root.A", 1, ("Dep.Payment", "OrderId", 2), ("Dep.Transfer", "OrderId", 1));
        var second = Group("Root.A", 2);

        var read = await ReadAllAsync(await WriteAsync(first, second));

        read.Count.ShouldBe(2);
        read[0].Type.ShouldBe("Root.A");
        read[0].Row.Values["Id"].GetInt32().ShouldBe(1);
        read[0].Attached.Select(x => (x.Type, x.LinkProperty, x.Rows.Count))
            .ShouldBe(new[] { ("Dep.Payment", "OrderId", 2), ("Dep.Transfer", "OrderId", 1) });
        read[0].Attached[0].Rows[1].Values["OrderId"].GetInt32().ShouldBe(1);
        read[1].Row.Values["Id"].GetInt32().ShouldBe(2);
        read[1].Attached.ShouldBeEmpty();
    }

    [Fact]
    public async Task Should_Produce_Same_Bytes_When_Same_Groups_Are_Written_Twice()
    {
        var once = await WriteAsync(Group("Root.A", 1, ("Dep.Payment", "OrderId", 3)), Group("Root.B", 7));
        var twice = await WriteAsync(Group("Root.A", 1, ("Dep.Payment", "OrderId", 3)), Group("Root.B", 7));

        twice.ShouldBe(once);
    }

    [Fact]
    public async Task Should_Read_No_Group_From_Empty_Stream()
    {
        (await ReadAllAsync(Array.Empty<byte>())).ShouldBeEmpty();
    }

    [Fact]
    public async Task Should_Keep_Group_On_One_Line_When_A_Value_Contains_Newlines()
    {
        var group = Group("Root.A", 1);
        group.Row.Values["Note"] = JsonSerializer.SerializeToElement("birinci\nikinci\r\nüçüncü", BootstrapJson.Options);

        var bytes = await WriteAsync(group, Group("Root.A", 2));
        var read = await ReadAllAsync(bytes);

        bytes.Count(b => b == (byte)'\n').ShouldBe(2);
        read.Count.ShouldBe(2);
        read[0].Row.Values["Note"].GetString().ShouldBe("birinci\nikinci\r\nüçüncü");
    }

    [Fact]
    public void Should_Count_Root_And_Attached_Rows_But_Not_Owned_Children()
    {
        var group = Group("Root.A", 1, ("Dep.Payment", "OrderId", 2), ("Dep.Transfer", "OrderId", 1));
        group.Row.Owned["Lines"] = new List<BootstrapRow> { Row(10, null), Row(11, null), Row(12, null) };

        group.CountRecords().ShouldBe(4);
    }

    [Theory]
    [InlineData("{bozuk")]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("")]
    public async Task Should_Fail_With_Hash_Mismatch_When_A_Line_Is_Not_A_Group(string corruptLine)
    {
        var valid = await WriteAsync(Group("Root.A", 1));
        var content = valid.Concat(Encoding.UTF8.GetBytes(corruptLine + "\n")).ToArray();

        var exception = await Should.ThrowAsync<BusinessException>(() => ReadAllAsync(content));

        exception.Code.ShouldBe(SyncErrorCodes.BootstrapHashMismatch);
        exception.Data["Section"].ShouldBe("Orders");
        exception.Data["Line"].ShouldBe(2L);
    }

    private static BootstrapRootGroup Group(string type, int id, params (string Type, string Link, int Count)[] attached)
    {
        return new BootstrapRootGroup
        {
            Type = type,
            Row = Row(id, null),
            Attached = attached
                .Select(a => new BootstrapAttachedRows
                {
                    Type = a.Type,
                    LinkProperty = a.Link,
                    Rows = Enumerable.Range(0, a.Count).Select(i => Row(id * 100 + i, (a.Link, id))).ToList()
                })
                .ToList()
        };
    }

    private static BootstrapRow Row(int id, (string Name, int Value)? link)
    {
        var row = new BootstrapRow();
        row.Values["Id"] = JsonSerializer.SerializeToElement(id, BootstrapJson.Options);

        if (link is { } l)
        {
            row.Values[l.Name] = JsonSerializer.SerializeToElement(l.Value, BootstrapJson.Options);
        }

        return row;
    }

    private static async Task<byte[]> WriteAsync(params BootstrapRootGroup[] groups)
    {
        using var stream = new MemoryStream();

        foreach (var group in groups)
        {
            await BootstrapRootGroupStream.WriteAsync(stream, group);
        }

        return stream.ToArray();
    }

    private static async Task<List<BootstrapRootGroup>> ReadAllAsync(byte[] content)
    {
        using var stream = new MemoryStream(content);
        var groups = new List<BootstrapRootGroup>();

        await foreach (var group in BootstrapRootGroupStream.ReadAsync(stream, "Orders"))
        {
            groups.Add(group);
        }

        return groups;
    }
}
