using JJMasterData.Commons.Data.Entity.Models;
using JJMasterData.Commons.Data.Entity.Repository;

namespace JJMasterData.Commons.Test.Data.Entity;

public class OrderByDataTest
{
    [Theory]
    [InlineData(null, "TenantId ASC,Id ASC")]
    [InlineData("Name DESC", "Name DESC,TenantId ASC,Id ASC")]
    [InlineData("Id DESC,Name ASC", "Id DESC,Name ASC,TenantId ASC")]
    [InlineData("tenantid DESC,id DESC", "tenantid DESC,id DESC")]
    public void AddIfMissingPreservesExistingOrderAndAppendsMissingKeyFields(string? original, string expected)
    {
        var orderBy = OrderByData.FromString(original);

        orderBy.AddIfMissing("TenantId", OrderByDirection.Asc)
            .AddIfMissing("Id", OrderByDirection.Asc);

        Assert.Equal(expected, orderBy.ToQueryParameter());
    }

    [Fact]
    public void Validate_ShouldReturnTrue_WhenFieldsAreEmpty()
    {
        var orderByData = new OrderByData();
        var elementFields = new ElementFieldList([]);

        var result = orderByData.Validate(elementFields);

        Assert.True(result);
    }

    [Fact]
    public void Validate_ShouldReturnTrue_WhenAllFieldsExistInElementFields()
    {
        var orderByData = new OrderByData();
        orderByData.AddOrReplace("Name", OrderByDirection.Asc);
        orderByData.AddOrReplace("Date", OrderByDirection.Desc);

        var elementFields = new ElementFieldList([
            new()
            {
                Name = "Name",
            },
            new()
            {
                Name = "Date"
            }
        ]);

        var result = orderByData.Validate(elementFields);

        Assert.True(result);
    }

    [Fact]
    public void Validate_ShouldReturnFalse_WhenSomeFieldsDoNotExistInElementFields()
    {
        var orderByData = new OrderByData();
        orderByData.AddOrReplace("Name", OrderByDirection.Asc);
        orderByData.AddOrReplace("Date", OrderByDirection.Desc);

        var elementFields = new ElementFieldList([
            new()
            {
                Name = "Name",
            }
        ]);

        var result = orderByData.Validate(elementFields);

        Assert.False(result);
    }

    [Fact]
    public void Sort_ShouldKeepRowValues_WhenSortingDictionaries()
    {
        var orderByData = OrderByData.FromString("Name DESC");
        var rows = new List<Dictionary<string, object?>>
        {
            new() { ["Id"] = 1, ["Name"] = "Alice" },
            new() { ["Id"] = 2, ["Name"] = "Bob" }
        };

        var result = orderByData.Sort(rows);

        Assert.Equal(2, result.Count);
        Assert.Equal(2, result[0]["Id"]);
        Assert.Equal("Bob", result[0]["Name"]);
        Assert.Equal(1, result[1]["Id"]);
        Assert.Equal(["Id", "Name"], result[0].Keys);
    }

    [Fact]
    public void Sort_ShouldApplyEveryField_WhenOrderHasMultipleFields()
    {
        var orderByData = OrderByData.FromString("category ASC,Price DESC");
        var rows = new List<Dictionary<string, object?>>
        {
            new() { ["Id"] = 1, ["Category"] = "B", ["Price"] = 10m },
            new() { ["Id"] = 2, ["Category"] = "A", ["Price"] = 5m },
            new() { ["Id"] = 3, ["Category"] = "A", ["Price"] = 20m },
            new() { ["Id"] = 4, ["Category"] = null, ["Price"] = 1m }
        };

        var result = orderByData.Sort(rows);

        Assert.Equal([4, 3, 2, 1], result.Select(row => row["Id"]));
    }

    [Fact]
    public void Sort_ShouldKeepOriginalOrder_WhenOrderIsEmptyOrFieldIsMissing()
    {
        var rows = new List<Dictionary<string, object?>>
        {
            new() { ["Id"] = 2 },
            new() { ["Id"] = 1 }
        };

        Assert.Equal([2, 1], new OrderByData().Sort(rows).Select(row => row["Id"]));
        Assert.Equal([2, 1], OrderByData.FromString("Missing ASC").Sort(rows).Select(row => row["Id"]));
    }
}
