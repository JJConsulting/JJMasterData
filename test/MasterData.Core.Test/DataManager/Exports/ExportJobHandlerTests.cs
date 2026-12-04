using JJConsulting.MasterData.Storage.Abstractions;
using JJMasterData.Commons.Background;
using JJMasterData.Commons.Data.Entity.Models;
using JJMasterData.Commons.Data.Entity.Repository;
using JJMasterData.Commons.Data.Entity.Repository.Abstractions;
using JJMasterData.Commons.Resources;
using JJMasterData.Commons.Security.Cryptography.Abstractions;
using JJMasterData.Core.Configuration.Options;
using JJMasterData.Core.DataDictionary.Models;
using JJMasterData.Core.DataManager.Exportation;
using JJMasterData.Core.DataManager.Exportation.Abstractions;
using JJMasterData.Core.DataManager;
using JJMasterData.Core.DataManager.Exportation.Background;
using JJMasterData.Core.DataManager.Expressions;
using JJMasterData.Core.DataManager.Expressions.Abstractions;
using JJMasterData.Core.DataManager.Expressions.Providers;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;

namespace JJMasterData.Core.Test.DataManager.Exports;

public sealed class ExportJobHandlerTests
{
    [Theory]
    [InlineData(null, "TenantId ASC,Id ASC", 10_000)]
    [InlineData("Name DESC", "Name DESC,TenantId ASC,Id ASC", 10_000)]
    [InlineData("Id DESC,Name ASC", "Id DESC,Name ASC,TenantId ASC", 10_000)]
    [InlineData("tenantid DESC,id DESC", "tenantid DESC,id DESC", 10_000)]
    [InlineData("Name DESC", "Name DESC,TenantId ASC,Id ASC", 100_000)]
    [InlineData("Name DESC", "Name DESC,TenantId ASC,Id ASC", 7_000)]
    public async Task ExportUsesAllPrimaryKeyFieldsOnEveryPage(string? orderBy, string expectedOrder, int recordsPerPage)
    {
        const int total = 20_001;
        var form = new FormElement { Name = "customers" };
        form.Options.ExportRecordsPerPage = recordsPerPage;
        form.Fields.Add(new FormElementField { Name = "TenantId", IsPk = true, Export = true });
        form.Fields.Add(new FormElementField { Name = "Id", IsPk = true, Export = true });
        form.Fields.Add(new FormElementField { Name = "Name", Export = true });
        form.Options.GridToolbarActions.ExportAction.FileName = "customers";
        var pages = new List<int>();
        var repository = new Mock<IEntityRepository>(MockBehavior.Strict);
        repository.Setup(r => r.GetDictionaryListResultAsync(form, It.IsAny<EntityParameters>(), It.IsAny<bool>()))
            .Returns((Element _, EntityParameters parameters, bool recoverTotal) =>
            {
                Assert.Equal(expectedOrder, parameters.OrderBy.ToQueryParameter());
                Assert.Equal(recordsPerPage, parameters.RecordsPerPage);
                Assert.Equal(parameters.CurrentPage == 1, recoverTotal);
                pages.Add(parameters.CurrentPage);
                var rows = Enumerable.Range(0, total)
                    .Skip((parameters.CurrentPage - 1) * parameters.RecordsPerPage)
                    .Take(parameters.RecordsPerPage)
                    .Select(id => new Dictionary<string, object?>
                    {
                        ["TenantId"] = id / 100,
                        ["Id"] = id % 100,
                        ["Name"] = "Repeated name"
                    }).ToList();
                return Task.FromResult(new DictionaryListResult(rows, recoverTotal ? total : -1));
            });
        var format = new RecordingExportFormat();
        var localizer = new Mock<IStringLocalizer<MasterDataResources>>();
        localizer.Setup(l => l[It.IsAny<string>()])
            .Returns((string name) => new LocalizedString(name, name));
        var handler = new ExportJobHandler(repository.Object, null!, new ExportFormatCatalog([format]),
            Mock.Of<IFileStorage>(), Options.Create(new MasterDataCoreOptions()), localizer.Object,
            Mock.Of<IMasterDataUser>());
        var request = new ExportRequest
        {
            FormElement = form,
            UserId = "test-user",
            FormatId = format.Id,
            ExportAllFields = true,
            OrderBy = orderBy,
            Filters = [],
            OptionsValues = [],
            UserValues = []
        };

        await handler.ExecuteAsync(request, new Progress<BackgroundJobProgress>(), TestContext.Current.CancellationToken);

        Assert.Equal(Enumerable.Range(1, (int)Math.Ceiling(total / (double)recordsPerPage)), pages);
        Assert.Equal(total, format.Keys.Count);
        Assert.Equal(total, format.Keys.Distinct().Count());
        Assert.Equal(Enumerable.Range(0, total).Select(id => (id / 100, id % 100)), format.Keys);
        Assert.Equal(orderBy, request.OrderBy);
    }

    [Fact]
    public async Task ExecuteAsync_ShouldApplyFiltersOnEveryPage_WhenFilterKeyCasingDiffersFromFieldName()
    {
        const int total = 25;
        var form = new FormElement { Name = "orders" };
        form.Options.ExportRecordsPerPage = 10;
        form.Fields.Add(new FormElementField { Name = "Id", IsPk = true, Export = true });
        form.Fields.Add(new FormElementField { Name = "CustomerId", Export = true });
        form.Options.GridToolbarActions.ExportAction.FileName = "orders";
        var pages = new List<int>();
        var repository = new Mock<IEntityRepository>(MockBehavior.Strict);
        repository.Setup(r => r.GetDictionaryListResultAsync(form, It.IsAny<EntityParameters>(), It.IsAny<bool>()))
            .Returns((Element _, EntityParameters parameters, bool recoverTotal) =>
            {
                Assert.True(parameters.Filters.TryGetValue("CustomerId", out var customerId));
                Assert.Equal(42, customerId);
                pages.Add(parameters.CurrentPage);
                var rows = Enumerable.Range(0, total)
                    .Skip((parameters.CurrentPage - 1) * parameters.RecordsPerPage)
                    .Take(parameters.RecordsPerPage)
                    .Select(id => new Dictionary<string, object?> { ["Id"] = id, ["CustomerId"] = 42 })
                    .ToList();
                return Task.FromResult(new DictionaryListResult(rows, recoverTotal ? total : -1));
            });
        var format = new RecordingExportFormat();
        var handler = CreateHandler(repository.Object, format, CreateExpressionsService());
        var request = CreateRequest(form, format, exportAllFields: true);
        request.Filters["customerid"] = 42;

        await handler.ExecuteAsync(request, new Progress<BackgroundJobProgress>(), TestContext.Current.CancellationToken);

        Assert.Equal([1, 2, 3], pages);
    }

    [Theory]
    [InlineData("1", true)]
    [InlineData("0", false)]
    public async Task ExecuteAsync_ShouldEvaluateColumnVisibilityWithUserValues_WhenExportingVisibleFields(
        string canSeeSecret, bool expectedVisible)
    {
        var form = new FormElement { Name = "accounts" };
        form.Fields.Add(new FormElementField { Name = "Id", IsPk = true, Export = true });
        form.Fields.Add(new FormElementField
        {
            Name = "Secret",
            Export = true,
            VisibleExpression = "val:{CanSeeSecret}"
        });
        form.Options.GridToolbarActions.ExportAction.FileName = "accounts";
        var repository = new Mock<IEntityRepository>(MockBehavior.Strict);
        repository.Setup(r => r.GetDictionaryListResultAsync(form, It.IsAny<EntityParameters>(), It.IsAny<bool>()))
            .ReturnsAsync(new DictionaryListResult([], 0));
        var format = new RecordingExportFormat();
        var handler = CreateHandler(repository.Object, format, CreateExpressionsService());
        var request = CreateRequest(form, format, exportAllFields: false);
        request.UserValues["CanSeeSecret"] = canSeeSecret;

        await handler.ExecuteAsync(request, new Progress<BackgroundJobProgress>(), TestContext.Current.CancellationToken);

        Assert.Equal(expectedVisible, format.ColumnNames.Contains("Secret"));
        Assert.Contains("Id", format.ColumnNames);
    }

    private static ExportJobHandler CreateHandler(
        IEntityRepository repository,
        IExportFormat format,
        ExpressionsService expressionsService)
    {
        var localizer = new Mock<IStringLocalizer<MasterDataResources>>();
        localizer.Setup(l => l[It.IsAny<string>()])
            .Returns((string name) => new LocalizedString(name, name));
        return new ExportJobHandler(repository, expressionsService, new ExportFormatCatalog([format]),
            Mock.Of<IFileStorage>(), Options.Create(new MasterDataCoreOptions()), localizer.Object,
            Mock.Of<IMasterDataUser>());
    }

    private static ExportRequest CreateRequest(FormElement form, IExportFormat format, bool exportAllFields)
    {
        return new ExportRequest
        {
            FormElement = form,
            UserId = "test-user",
            FormatId = format.Id,
            ExportAllFields = exportAllFields,
            Filters = [],
            OptionsValues = [],
            UserValues = []
        };
    }

    private static ExpressionsService CreateExpressionsService()
    {
        IExpressionProvider[] providers = [new ValueExpressionProvider()];
        var expressionParser = new ExpressionParser(
            Mock.Of<IHttpContextAccessor>(),
            Mock.Of<IMasterDataUser>(),
            Mock.Of<ILogger<ExpressionParser>>());

        return new ExpressionsService(
            providers,
            expressionParser,
            Mock.Of<IEncryptionService>(),
            Mock.Of<ILogger<ExpressionsService>>());
    }

    private sealed class RecordingExportOptions : ExportFormatOptions;

    private sealed class RecordingExportFormat : IExportFormat<RecordingExportOptions>
    {
        public string Id => "recording";
        public string DisplayName => "Recording";
        public string FileExtension => "txt";
        public List<(int TenantId, int Id)> Keys { get; } = [];
        public List<string> ColumnNames { get; } = [];

        public async Task WriteAsync(ExportContext context, RecordingExportOptions options, Stream output,
            CancellationToken cancellationToken)
        {
            ColumnNames.AddRange(context.Columns.Select(column => column.Name));
            await foreach (var row in context.Rows.WithCancellation(cancellationToken))
            {
                if (row.TryGetValue("TenantId", out var tenantId))
                    Keys.Add(((int)tenantId!, (int)row["Id"]!));
            }
        }
    }
}
