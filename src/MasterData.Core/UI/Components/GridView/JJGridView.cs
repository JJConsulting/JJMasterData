using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading.Tasks;
using System.Web;
using JJConsulting.FontAwesome;
using JJConsulting.Html;
using JJConsulting.Html.Bootstrap.Components;
using JJConsulting.Html.Bootstrap.Extensions;
using JJConsulting.Html.Bootstrap.Models;
using JJConsulting.Html.Extensions;
using JJMasterData.Commons;
using JJMasterData.Commons.Background;
using JJMasterData.Commons.Data.Entity.Models;
using JJMasterData.Commons.Data.Entity.Repository;
using JJMasterData.Commons.Data.Entity.Repository.Abstractions;
using JJMasterData.Commons.Exceptions;
using JJMasterData.Commons.Security;
using JJMasterData.Commons.Tasks;
using JJMasterData.Commons.Util;
using JJMasterData.Core.DataDictionary.Models;
using JJMasterData.Core.DataDictionary.Models.Actions;
using JJMasterData.Core.DataManager;
using JJMasterData.Core.DataManager.Exportation.Configuration;
using JJMasterData.Core.DataManager.Expressions;
using JJMasterData.Core.DataManager.Models;
using JJMasterData.Core.DataManager.Services;
using JJMasterData.Core.Html.Templates;
using JJMasterData.Core.Logging;
using JJMasterData.Core.UI.Events;
using JJMasterData.Core.UI.Events.Args;

using JJMasterData.Core.UI.Routing;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;


// ReSharper disable UnusedMember.Local

namespace JJMasterData.Core.UI.Components;

/// <summary>
/// Display the database values in a table,
/// where each field represents a column and each record represents a row.
/// Allows pagination, multiple filters, layout configuration and field sorting
/// </summary>
public class JJGridView : AsyncComponent
{
    #region Events
    

    public event EventHandler<GridCellEventArgs>? OnRenderCell;
    
    /// <summary>
    /// Event fired when rendering the checkbox used to select the Grid row.
    /// <para/>Fired only when EnableMultiSelect property is enabled.
    /// </summary>
    public event EventHandler<GridSelectedCellEventArgs>? OnRenderSelectedCell;
    /// <summary>
    /// Event fired to retrieve table data
    /// </summary>
    /// <remarks>
    /// The component uses the following rule to retrieve grid data:
    /// <para/>1) Use the DataSource property;
    /// <para/>2) If the DataSource property is null, try to execute the OnDataLoad action;
    /// <para/>3) If the OnDataLoad action is not implemented, try to retrieve
    /// using the proc informed in the FormElement;
    /// </remarks>
    public event GridDataLoadEventHandler? OnDataLoadAsync;
    public event EventHandler<ActionEventArgs>? OnRenderAction;
    public event AsyncEventHandler<GridFilterLoadEventArgs>? OnFilterLoadAsync
    {
        add => Filter.OnFilterLoadAsync += value;
        remove => Filter.OnFilterLoadAsync -= value;
    }
    public event EventHandler<GridToolbarActionEventArgs>? OnRenderToolbarAction;
    public event AsyncEventHandler<GridRenderEventArgs>? OnBeforeTableRenderAsync;
    public event AsyncEventHandler<GridRenderEventArgs>? OnAfterTableRenderAsync;
    public event EventHandler<GridRowEventArgs>? OnRenderRow;
    #endregion

    #region Properties
    private RouteContext? _routeContext;
    private OrderByData? _currentOrder;
    private string? _selectedRowsId;
    private int _currentPage;
    private int? _totalOfPages;
    private GridSettings? _currentSettings;
    private GridSettingsForm? _gridSettingsForm;
    private ExportOptions? _currentExportConfig;
    private GridFilter? _filter;
    private List<Dictionary<string,object?>>? _dataSource;
    private List<FormElementField>? _pkFields;
    private Dictionary<string, object?>? _defaultValues;
    private FormStateData? _formStateData;
    private ActionMap? _currentActionMap;
    private bool _isCustomCurrentActionMap;
    private JJDataImportation? _dataImportation;
    private JJDataExportation? _dataExportation;
    private GridScripts? _gridScripts;
    
    internal IGridPreferenceStore PreferenceStore { get; }

    private readonly FieldValidationService _fieldValidationService;
    private readonly UrlRedirectService _urlRedirectService;
    
    public Dictionary<string, object?> UserValues { get; set; } = new(StringComparer.InvariantCultureIgnoreCase);
    
    internal JJDataImportation DataImportation
    {
        get
        {
            if (_dataImportation != null)
                return _dataImportation;

            _dataImportation = ComponentFactory.DataImportation.Create(FormElement);
            _dataImportation.UserValues = UserValues;
            _dataImportation.ProcessOptions = ImportAction.ProcessOptions;
            _dataImportation.Name = $"{Name}-importation";

            return _dataImportation;
        }
    }

    public JJDataExportation DataExportation
    {
        get
        {
            if (_dataExportation != null)
                return _dataExportation;
            
            _dataExportation = ComponentFactory.DataExportation.Create(FormElement);
            _dataExportation.Name = Name;
            _dataExportation.ExportOptions = CurrentExportConfig;
            _dataExportation.UserValues = UserValues;
            _dataExportation.ProcessOptions = ExportAction.ProcessOptions;
            return _dataExportation;
        }
    }

    private List<FormElementField> PrimaryKeyFields
    {
        get
        {
            if (_pkFields != null) 
                return _pkFields;

            if (FormElement == null)
                throw new ArgumentNullException(nameof(FormElement));

            _pkFields = FormElement.Fields.FindAll(x => x.IsPk);

            return _pkFields;
        }
    }

    internal async ValueTask<List<FormElementField>> GetVisibleFieldsAsync()
    {
        var defaultValues = await GetDefaultValuesAsync();
        var formStateData = new FormStateData(defaultValues, UserValues, PageState.List);
        var fields = new List<FormElementField>();

        foreach (var field in FormElement.Fields)
        {
            if (VisibleAtGrid(field))
            {
                var isVisible = ExpressionsService.GetBoolValue(field.VisibleExpression, formStateData);
                if (isVisible) 
                    fields.Add(field);
            }
        }

        return fields;
    }

    private static bool VisibleAtGrid(FormElementField field)
    {
        return field.DataBehavior is not FieldBehavior.WriteOnly && field.DataBehavior is not FieldBehavior.Virtual;
    }

    /// <summary>
    /// <see cref="FormElement"/>
    /// </summary>
    public FormElement FormElement { get; set; }
    
    /// DataSource is the property responsible for controlling the data source.
    /// The component uses the following rule to retrieve grid data:
    /// <para/>1) Use the DataSource property;
    /// <para/>2) If the DataSource property is null, try to execute the OnDataLoad action;
    /// <para/>3) If the OnDataLoad action is not implemented, try to retrieve
    /// Using the stored procedure informed in the FormElement;
    public List<Dictionary<string,object?>>? DataSource
    {
        get => _dataSource;
        set
        {
            _dataSource = value;
            if (value == null)
                return;
            IsUserSetDataSource = true;
        }
    }

    private bool IsUserSetDataSource { get; set; }
    
    public bool ShowTitle { get; set; }

    /// <summary>
    /// Renders the filter and toolbar in a card header and the table in the card body.
    /// Default value = true.
    /// </summary>
    public bool ShowAsCard { get; set; } = true;
    
    public List<TitleAction>? TitleActions { get; set; }
    
    public bool EnableFilter { get; set; }

    public string? ParentComponentName { get; set; }
    
    public bool ShowToolbar { get; set; }

    /// <summary>
    /// Retrieve the order of the table,
    /// by default uses the first field of the primary key
    /// </summary>
    /// <returns>Current table order</returns>
    /// <remarks>
    /// For more than one field use comma ex:
    /// "Field1 ASC, Field2 DESC, Field3 ASC"
    /// </remarks>
    public OrderByData CurrentOrder
    {
        get
        {
            if (_currentOrder != null)
                return _currentOrder;
            
            if (!CurrentContext.HttpContext!.Request.HasFormContentType)
            {
                if (MaintainValuesOnLoad)
                {
                    var tableOrder = PreferenceStore.GetOrder(Name);
                    if (tableOrder != null)
                    {
                        _currentOrder = OrderByData.FromString(tableOrder);
                    }
                }
            }
            else
            {
                var order = CurrentContext.HttpContext!.Request.GetFormValue($"grid-view-order-{Name}");
                _currentOrder = OrderByData.FromString(order);
                if (_currentOrder == null)
                {
                    var tableOrder = PreferenceStore.GetOrder(Name);
                    if (tableOrder != null)
                    {
                        _currentOrder = OrderByData.FromString(tableOrder);
                    }
                    else
                    {
                        _currentOrder = new OrderByData();
                    }
                }
            }

            CurrentOrder = _currentOrder ?? new OrderByData();
            return _currentOrder!;
        }
        set
        {
            if (MaintainValuesOnLoad)
                PreferenceStore.SetOrder(Name, value.ToQueryParameter());
            
            _currentOrder = value;
        }
    }

    public int CurrentPage
    {
        get
        {
            if (_currentPage != 0)
            {
                return _currentPage;
            }

            if (CurrentContext.HttpContext!.Request.HasFormContentType)
            {
                var currentPage = 1;
                var tablePageId = $"grid-view-page-{Name}";
                if (CurrentContext.HttpContext!.Request.Form.TryGetValue(tablePageId, out var pageString))
                {
                    if (int.TryParse(pageString, out var page))
                        currentPage = page;
                }
                else if (MaintainValuesOnLoad && PaginationType is GridPaginationType.Buttons)
                {
                    currentPage = GetPageFromPreferences();
                }

                CurrentPage = currentPage;
            }
            else
            {
                var page = 1;
                if (MaintainValuesOnLoad && PaginationType is GridPaginationType.Buttons)
                {
                    page = GetPageFromPreferences();
                }

                _currentPage = page;
            }

            return _currentPage;
        }
        set
        {
            if (MaintainValuesOnLoad && PaginationType is GridPaginationType.Buttons)
                PreferenceStore.SetCurrentPage(Name, value);

            _currentPage = value;
        }
    }

    private int GetPageFromPreferences() => PreferenceStore.GetCurrentPage(Name) ?? 1;

    public int TotalOfPages
    {
        get
        {
            if (_totalOfPages is not null)
                return _totalOfPages.Value;

            _totalOfPages = (int)Math.Ceiling(TotalOfRecords / (double)CurrentSettings.RecordsPerPage);

            return _totalOfPages.Value;
        }
    }

    internal GridSettingsForm GridSettingsForm => _gridSettingsForm ??= new(Name, CurrentContext, StringLocalizer);

    /// <summary>
    /// <see cref="GridSettings"/>
    /// </summary>
    public GridSettings CurrentSettings
    {
        get
        {
            if (_currentSettings != null)
                return _currentSettings;
            
            var action = CurrentActionMap?.GetAction<ConfigAction>(FormElement);
            if (action is not null)
            {
                CurrentSettings = GridSettingsForm.LoadFromForm();
                return _currentSettings!;
            }

            if (MaintainValuesOnLoad)
                _currentSettings = PreferenceStore.GetSettings(Name);

            _currentSettings ??= GridSettingsForm.LoadFromForm();
            
            return _currentSettings!;
        }
        set
        {
            if (MaintainValuesOnLoad)
                PreferenceStore.SetSettings(Name, value);

            _currentSettings = value;
        }
    }

    internal void SetInitialSettings(GridSettings settings) => _currentSettings = settings;

    internal GridFilter Filter
    {
        get
        {
            if (_filter != null) 
                return _filter;
            
            _filter = new GridFilter(this);

            return _filter;
        }
    }

    public ExportOptions CurrentExportConfig
    {
        get
        {
            if (_currentExportConfig != null)
                return _currentExportConfig;

            _currentExportConfig = new ExportOptions();
            if (CurrentContext.HttpContext!.Request.HasFormContentType)
            {
                _currentExportConfig = ExportOptions.LoadFromForm(CurrentContext, Name);
            }

            return _currentExportConfig;
        }
        set => _currentExportConfig = value;
    }

    public bool EnableEditMode { get; set; }

    /// <remarks>
    /// Even when set to false, the grid respects the CurrentOrder property
    /// </remarks>
    public bool EnableSorting { get; set; }

    public bool EnableMultiSelect { get; set; }

    /// <summary>
    /// Keep grid display settings and navigation state in the configured preference store,
    /// and recover on the first page load. (Default = false)
    /// </summary>
    /// <remarks>
    /// When using this property, we recommend changing the object's [Name] parameter.
    /// The [Name] property identifies the grid in the preference store.
    /// </remarks>
    public bool MaintainValuesOnLoad { get; set; }

    /// <summary>
    /// Show the header when no records are found.
    /// </summary>
    public bool ShowHeaderWhenEmpty { get; set; }

    /// <summary>
    /// Gets or sets the text to be displayed on the empty data row when a JJGridView control contains no records.
    /// </summary>
    /// <remarks>
    /// Default value = (There is no record to be displayed).
    /// <para/>
    /// To hide the columns when displaying the message see the method
    /// <seealso cref="ShowHeaderWhenEmpty"/>.
    /// </remarks>
    public string? EmptyDataText { get; set; }

    /// <summary>
    /// Display pagination controls (Default = true)
    /// </summary>
    /// <remarks>
    /// Hide all pagination buttons
    /// but keep the default pagination controls.
    /// <para/>
    /// The Pagination will be displayed if the number of grid records exceeds the minimum number of records on a page.
    /// <para/>
    /// If the CurrentPage property is equal to zero, pagination will not be displayed.
    /// <para/>
    /// If the CurrentUI.RecordsPerPage property is equal to zero, pagination will not be displayed.
    /// <para/>
    /// If the TotalRecords property is equal to zero, pagination will not be displayed.
    /// </remarks>
    public bool ShowPaging { get; set; }

    /// <summary>
    /// Key-Value pairs with the errors.
    /// </summary>
    // ReSharper disable once CollectionNeverUpdated.Global
    public Dictionary<string, string> Errors { get; set; } = new Dictionary<string, string>();

    /// <summary>
    /// When reloading the panel, keep the values entered in the form.
    /// Valid only when EnableEditMode property is enabled
    /// (Default=True)
    /// </summary>
    public bool AutoReloadFormFields { get; set; }

    /// <summary>
    /// Values to be replaced by relationship.
    /// If the field name exists in the relationship, the value will be replaced
    /// </summary>
    /// <remarks>
    /// Key = Field name, Value=Field value
    /// </remarks>
    public Dictionary<string, object> RelationValues { get; set; }

    public HeadingSize TitleSize { get; set; } 

    public int TotalOfRecords { get; set; }

    public LegendAction LegendAction => ToolbarActions.LegendAction;
    public RefreshAction RefreshAction => ToolbarActions.RefreshAction;
    public FilterAction FilterAction => ToolbarActions.FilterAction;
    public ImportAction ImportAction => ToolbarActions.ImportAction;
    public ExportAction ExportAction => ToolbarActions.ExportAction;
    public ConfigAction ConfigAction => ToolbarActions.ConfigAction;
    public SortAction SortAction => ToolbarActions.SortAction;
    public InsertAction InsertAction => ToolbarActions.InsertAction;
    
    public ViewAction ViewAction => TableActions.ViewAction;
    public EditAction EditAction => TableActions.EditAction;
    public DeleteAction DeleteAction => TableActions.DeleteAction;
    
    public GridToolbarActionList ToolbarActions => FormElement.Options.GridToolbarActions;
    public GridTableActionList TableActions => FormElement.Options.GridTableActions;
    
    private ActionMap? CurrentActionMap
    {
        get
        {
            if (_currentActionMap != null || _isCustomCurrentActionMap) 
                return _currentActionMap;
            var encryptedActionMap = CurrentContext.HttpContext!.Request.GetFormValue($"grid-view-action-map-{Name}");
            if (string.IsNullOrEmpty(encryptedActionMap))
                return null;

            _currentActionMap = DataProtectionService.UnprotectActionMap(encryptedActionMap);
            return _currentActionMap;
        }
        set
        {
            _currentActionMap = value;
            _isCustomCurrentActionMap = true;
        }
    }

    private string? SelectedRowsId
    {
        get => _selectedRowsId ??= CurrentContext.HttpContext!.Request.GetFormValue($"grid-view-selected-rows-{Name}");
        set => _selectedRowsId = value ?? "";
    }
    
    protected RouteContext RouteContext
    {
        get
        {
            if (_routeContext != null)
                return _routeContext;

            var factory = new RouteContextFactory(CurrentContext, DataProtectionService);
            _routeContext = factory.Create();
            
            return _routeContext;
        }
    }
    
    internal ComponentContext ComponentContext => RouteContext.ComponentContext;

    
    #endregion

    #region Injected Services
    internal ExpressionsService ExpressionsService { get; }
    internal FormValuesService FormValuesService { get; }
    internal FieldValuesService FieldValuesService { get; }
    internal IStringLocalizer<MasterDataResources> StringLocalizer { get; }

    internal HtmlTemplateRenderer HtmlTemplateRenderer { get; }
    internal IComponentFactory ComponentFactory { get; }
    internal IEntityRepository EntityRepository { get; }

    internal GridScripts Scripts => _gridScripts ??= new GridScripts(this);

    internal IHttpContextAccessor CurrentContext { get; }
    internal DataItemService DataItemService { get; }
    internal DataProtectionService DataProtectionService { get; }
    internal ILogger<JJGridView> Logger { get; }
    internal FieldFormattingService FieldFormattingService { get; }

    #endregion

    #region Constructors

    internal JJGridView(
        FormElement formElement,
        IHttpContextAccessor currentContext,
        IEntityRepository entityRepository,
        DataProtectionService dataProtectionService,
        DataItemService dataItemService,
        ExpressionsService expressionsService,
        FormValuesService formValuesService,
        FieldFormattingService fieldFormattingService,
        FieldValuesService fieldValuesService,
        FieldValidationService fieldValidationService,
        IStringLocalizer<MasterDataResources> stringLocalizer,
        UrlRedirectService urlRedirectService,
        HtmlTemplateRenderer htmlTemplateRenderer,
        ILogger<JJGridView> logger,
        IComponentFactory componentFactory,
        IGridPreferenceStore preferenceStore)
    {
        PreferenceStore = preferenceStore;
        Name = formElement.Name.ToLowerInvariant();
        FormElement = formElement;
        ShowTitle =  formElement.Options.Grid.ShowTitle;
        EnableFilter = true;
        EnableSorting = formElement.Options.Grid.EnableSorting;
        ShowHeaderWhenEmpty = formElement.Options.Grid.ShowHeaderWhenEmpty;
        ShowPaging = formElement.Options.Grid.ShowPagging;
        ShowToolbar = formElement.Options.Grid.ShowToolBar;
        EmptyDataText = formElement.Options.Grid.EmptyDataText;
        AutoReloadFormFields = true;
        RelationValues = new Dictionary<string, object>();
        TitleSize = formElement.TitleSize;
        
        ExpressionsService = expressionsService;
        DataProtectionService = dataProtectionService;
        StringLocalizer = stringLocalizer;
        _urlRedirectService = urlRedirectService;
        HtmlTemplateRenderer = htmlTemplateRenderer;
        Logger = logger;
        ComponentFactory = componentFactory;
        EntityRepository = entityRepository;
        CurrentContext = currentContext;
        DataItemService = dataItemService;
        FormValuesService = formValuesService;
        FieldValuesService = fieldValuesService;
        _fieldValidationService = fieldValidationService;
        FieldFormattingService = fieldFormattingService;
    }

    #endregion

    protected override async Task<ComponentResult> BuildResultAsync()
    {
        if (!RouteContext.CanRender(FormElement))
            return EmptyComponentResult.Value;
        
        if (ComponentContext is ComponentContext.GridViewReload)
            return new ContentComponentResult(await GetTableHtmlBuilder());
        
        if (ComponentContext is ComponentContext.DataExportation)
            return await GetExportationResult();

        if (ComponentContext is ComponentContext.DownloadFile)
            return await ComponentFactory.Downloader.Create().GetDownloadResultAsync();
        
        if (ComponentContext is ComponentContext.GridViewRow)
        {
            var rowIndex = int.Parse(CurrentContext.HttpContext!.Request.Query["gridViewRowIndex"].ToString());
            var filters = await GetCurrentFilterAsync();

            await SetDataSource(filters);
            
            var htmlResponse = await GetTableRowHtmlAsync(rowIndex);

            return new ContentComponentResult(new HtmlBuilder(htmlResponse, encode: false));
        }
        
        if (ComponentContext is ComponentContext.GridViewScrollPagination)
        {
            var filters = await GetCurrentFilterAsync();
            await SetDataSource(filters);

            var htmlBuilder = new HtmlBuilder();
            var visibleFields = await GetVisibleFieldsAsync();
            await CreateTableBody(visibleFields).AppendRows(htmlBuilder);
            
            return new ContentComponentResult(htmlBuilder);
        }

        if (ComponentContext is ComponentContext.GridViewSelectAllRows)
        {
            string selectedRows = await GetEncryptedSelectedRowsAsync();
            
            return new JsonComponentResult(new {selectedRows});
        }

        if (ComponentContext is ComponentContext.GridViewFilterReload)
        {
            var html = await Filter.GetFilterHtml();
            
            return new ContentComponentResult(html);
        }
        
        if (ComponentContext is ComponentContext.SearchBoxFilter)
        {
            var fieldName = CurrentContext.HttpContext!.Request.Query["fieldName"];
            var field = FormElement.Fields[fieldName!];
            var formStateData = new FormStateData(await GetCurrentFilterAsync(), UserValues, PageState.Filter);
            var jjSearchBox = ComponentFactory.Controls.Create(FormElement,field, formStateData, Name) as JJSearchBox;
            jjSearchBox!.Name = GridFilter.FilterFieldPrefix + jjSearchBox.Name;
            return await jjSearchBox.GetItemsResult();
        }

        if (ComponentContext is ComponentContext.HierarchyFilter)
        {
            var fieldName = CurrentContext.HttpContext!.Request.Query["fieldName"];
            var field = FormElement.Fields[fieldName!];
            var formStateData = new FormStateData(await GetCurrentFilterAsync(), UserValues, PageState.Filter);
            var hierarchy = ComponentFactory.Controls.Create(FormElement, field, formStateData, Name) as JJHierarchy;
            hierarchy!.Name = GridFilter.FilterFieldPrefix + hierarchy.Name;
            return await hierarchy.GetResultAsync();
        }

        if (ComponentContext is ComponentContext.UrlRedirect)
        {
            return await _urlRedirectService.GetUrlRedirectResult(this,CurrentActionMap!);
        }
        
        HtmlBuilder? sqlActionError = null;
        
        var currentAction = CurrentActionMap?.GetAction(FormElement);
        
        if (currentAction is SqlCommandAction sqlCommandAction)
        {
            var sqlResult = await ExecuteSqlCommand(sqlCommandAction);
            if (sqlResult == EmptyComponentResult.Value)
                CurrentActionMap = null;
            else if (sqlResult is RedirectComponentResult redirectResult)
            {
                return redirectResult;
            }
            else if(sqlResult is RenderedComponentResult result)
            {
                sqlActionError = result.HtmlBuilder;
            }
        }

        var gridHtml = await GetHtmlBuilderAsync();

        if (Errors.Count > 0)
            gridHtml.PrependComponent(new JJValidationSummary(Errors));
        
        if (sqlActionError is not null)
        {
            gridHtml.Append(sqlActionError);
        }
        
        return new RenderedComponentResult(gridHtml);
    }

    internal async Task<HtmlBuilder> GetHtmlBuilderAsync()
    {
        var div = new HtmlBuilder(HtmlTag.Div);
        div.WithAttribute("id", Name);
        
        if (ShowTitle)
            div.AppendComponent(GetTitle());

        if (!ShowAsCard)
        {
            await AppendGridContentAsync(div, div, div);
            return div;
        }

        var header = new HtmlBuilder(HtmlTag.Div).WithCssClass("card-header");
        var body = new HtmlBuilder(HtmlTag.Div).WithCssClass("card-body");

        await AppendGridContentAsync(header, body, body);

        div.Append(HtmlTag.Div, card =>
        {
            card.WithCssClass("card");
            card.AppendIf(FilterAction.IsVisible || ShowToolbar, () => header);
            card.Append(body);
        });

        return div;
    }

    private async Task AppendGridContentAsync(HtmlBuilder header, HtmlBuilder beforeTable, HtmlBuilder body)
    {
        if (FilterAction.IsVisible)
            header.Append(await Filter.GetFilterHtml());

        if (OnBeforeTableRenderAsync is not null)
        {
            await OnBeforeTableRenderAsync(this, new()
            {
                HtmlBuilder = beforeTable
            });
        }

        if (ShowToolbar)
            header.Append((await GetToolbarHtmlAsync()).WithCssClassIf(!ShowAsCard, "mb-3"));

        body.Append(await GetTableHtmlBuilder());
            
        if (OnAfterTableRenderAsync is not null)
        {
            await OnAfterTableRenderAsync(this, new()
            {
                HtmlBuilder = body
            });
        }
    }

    public ValueTask<Dictionary<string, object?>> GetCurrentFilterAsync()
    {
        return Filter.GetCurrentFilterAsync();
    }
    
    public void SetCurrentFilter(string key, object value)
    {
        Filter.SetCurrentFilter(key, value);
    }

    public async Task<string> GetTableHtmlAsync() => (await GetTableHtmlBuilder()).ToString();

    private async Task<HtmlBuilder> GetTableHtmlBuilder()
    {
        AssertProperties();
        
        var html = new HtmlBuilder(HtmlTag.Div);
        var filters = await GetCurrentFilterAsync();

        await SetDataSource(filters);

        var totalOfPages = TotalOfPages;
        
        html.WithAttribute("id", $"grid-view-table-{Name}");

        if (SortAction.IsVisible)
        {
            var sortConfig = await GetSortingConfigAsync();
            html.Append(sortConfig);
        }
        
        html.AppendRange(GetHiddenInputs(filters));

        if (CurrentPage <= 0 || (CurrentPage > totalOfPages && totalOfPages != 0))
        {
            html.AppendComponent(GetPaginationWarningAlert(totalOfPages));
        }
        else
        {
            if (PaginationType == GridPaginationType.Scroll)
            {
                var wrapper = new HtmlBuilder(HtmlTag.Div)
                    .WithCssClass("d-flex align-items-center justify-content-end")
                    .Append(HtmlTag.P, p =>
                    {
                        p.WithCssClass("fs-9 text-muted m-0")
                            .Append(HtmlTag.Strong, strong =>
                            {
                                strong.WithId($"{Name}-total-of-records");
                                strong.AppendText(TotalOfRecords.ToString());
                            })
                            .AppendText($" {StringLocalizer["record(s)"]}");
                    });
                html.Append(wrapper);
            }
            html.Append(await GetGridTableHtmlBuilder(filters));
            
            if (DataSource?.Count == 0 && !string.IsNullOrEmpty(EmptyDataText))
                html.Append(GetNoRecordsAlert(filters));
            
            if (IsPagingEnabled() && PaginationType == GridPaginationType.Buttons)
            {
                var gridPagination = new GridPagination(this);

                html.Append(gridPagination.GetHtmlBuilder());
            }
        }

        if (ShowToolbar)
        {
            html.Append(await GetSettingsHtml());

            html.Append(await GetExportHtml());

            html.Append(await GetCaptionHtml());
        }

        html.AppendDiv(div => div.WithCssClass("clearfix"));

        return html;
    }
    
    private GridToolbar CreateToolbar()
    {
        var toolbar = new GridToolbar(this);
        toolbar.OnRenderToolbarAction += OnRenderToolbarAction;

        return toolbar;
    }
    
    private async ValueTask<HtmlBuilder> GetGridTableHtmlBuilder(Dictionary<string, object?> filters)
    {
        var visibleFields = await GetVisibleFieldsAsync();

        var table = new GridTable(this, visibleFields, filters);

        ConfigureTableBody(table.Body);

        return await table.GetHtmlBuilderAsync();
    }

    private GridTableBody CreateTableBody(List<FormElementField> visibleFields)
    {
        var body = new GridTableBody(this, visibleFields);
        ConfigureTableBody(body);

        return body;
    }

    private void ConfigureTableBody(GridTableBody body)
    {
        body.OnRenderAction += OnRenderAction;
        body.OnRenderCell += OnRenderCell;
        body.OnRenderSelectedCell += OnRenderSelectedCell;
        body.OnRenderRow += OnRenderRow;
    }

    public GridPaginationType PaginationType => FormElement.Options.Grid.PaginationType;

    private JJAlert GetPaginationWarningAlert(int totalPages)
    {
        return new JJAlert
        {
            Title = StringLocalizer["Warning"],
            Content = new HtmlBuilder(HtmlTag.Span)
                .AppendText(StringLocalizer["Page must be between 1 and {0}.",totalPages])
                .AppendA(a =>
                {
                    a.AppendText("Click here to go to the first page.");
                    a.WithHref($"javascript:{Scripts.GetPaginationScript(1)}");
                }),
            Color = BootstrapColor.Warning,
            Icon = FontAwesomeIcon.SolidTriangleExclamation
        };
    }

    private List<HtmlBuilder> GetHiddenInputs(Dictionary<string, object?> filters)
    {
        var hiddenInputs = new List<HtmlBuilder>
        {
            new HtmlBuilder().AppendHiddenInput($"grid-view-order-{Name}", CurrentOrder.ToQueryParameter()),
            new HtmlBuilder().AppendHiddenInput($"grid-view-page-{Name}", CurrentPage.ToString()),
            new HtmlBuilder().AppendHiddenInput($"grid-view-action-map-{Name}", DataProtectionService.ProtectObject(CurrentActionMap) ?? string.Empty),
            new HtmlBuilder().AppendHiddenInput($"grid-view-row-{Name}", string.Empty),
            new HtmlBuilder().AppendHiddenInput($"grid-view-filters-{Name}", DataProtectionService.ProtectObject(filters) ?? string.Empty)
        };

        if (EnableMultiSelect)
        {
            hiddenInputs.Add(new HtmlBuilder().AppendHiddenInput($"grid-view-selected-rows-{Name}", SelectedRowsId ?? string.Empty));
        }

        return hiddenInputs;
    }

    private async Task<string> GetTableRowHtmlAsync(int rowIndex)
    {
        var row = DataSource?[rowIndex];
        var visibleFields = await GetVisibleFieldsAsync();

        var html = new HtmlBuilder();
        await CreateTableBody(visibleFields)
            .AppendTds(html, row ?? new Dictionary<string, object?>(), rowIndex);

        return html.ToString();
    }
    
    public string GetTitleHtml()
    {
        return GetTitle().GetHtml();
    }
    
    internal JJTitle GetTitle()
    {
        return ComponentFactory.Title.Create(FormElement, new FormStateData(RelationValues!,UserValues, PageState.List), TitleActions);
    }

    internal HtmlBuilder GetToolbarHtmlBuilder(FormStateData formStateData) =>
        CreateToolbar().GetHtmlBuilder(formStateData);

    public ValueTask<HtmlBuilder> GetFilterHtmlAsync() => Filter.GetFilterHtml();

    public async ValueTask<HtmlBuilder> GetToolbarHtmlAsync()
    {
        var formStateData = await GetFormStateDataAsync();
        return GetToolbarHtmlBuilder(formStateData);
    }

    private Task<HtmlBuilder> GetSortingConfigAsync() => new GridSortingConfig(this).GetHtmlBuilderAsync();

    private Task<ComponentResult> ExecuteSqlCommand(SqlCommandAction? action)
    {
        if (action is null)
            throw new JJMasterDataException("Action not found at your FormElement");
        
        var gridSqlAction = new GridSqlCommandAction(this);
        
        return gridSqlAction.ExecuteSqlCommand(CurrentActionMap!, action);
    }

    private void AssertProperties()
    {
        if (FormElement == null)
            throw new ArgumentNullException(nameof(FormElement));

        if (EnableMultiSelect && PrimaryKeyFields.Count == 0)
            throw new JJMasterDataException(
                    "It is not allowed to enable multiple selection without defining a primary key in the data dictionary");
    }

    private HtmlBuilder GetNoRecordsAlert(Dictionary<string, object?> filters)
    {
        var hasFilter = Filter.HasFilter(filters);

        return new HtmlBuilder(HtmlTag.Div)
            .WithCssClass("text-center text-body-secondary py-5 px-3")
            .Append(HtmlTag.Div, circle =>
            {
                circle.WithCssClass("rounded-circle bg-body d-flex align-items-center justify-content-center mb-3 mx-auto");
                circle.WithStyle("width:72px;height:72px;");
                circle.Append(HtmlTag.I, icon =>
                {
                    icon.WithCssClass(hasFilter ? "fa-solid fa-filter-circle-xmark" : "fa-solid fa-table-list");
                    icon.WithCssClass("fs-3 text-primary");
                    icon.WithAttribute("aria-hidden", "true");
                });
            })
            .Append(HtmlTag.H5, h5 =>
            {
                h5.WithCssClass("mb-2 text-body");
                h5.AppendText(StringLocalizer[EmptyDataText!]);
            })
            .AppendIf(hasFilter, HtmlTag.P, p =>
            {
                p.WithCssClass("fs-9 mb-0");
                p.AppendText(StringLocalizer["There are filters applied for this query."]);
            });
    }

    private async ValueTask<Dictionary<string, object?>> GetDefaultValuesAsync() => _defaultValues ??=
        await FieldValuesService.GetDefaultValuesAsync(FormElement, new FormStateData(new Dictionary<string, object?>(), UserValues, PageState.List));

    internal async ValueTask<FormStateData> GetFormStateDataAsync()
    {
        if (_formStateData == null)
        {
            var defaultValues = await FieldValuesService.GetDefaultValuesAsync(FormElement, new FormStateData(new Dictionary<string, object?>(RelationValues!),UserValues, PageState.List));
            var userValues = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
            var filterValues = await GetCurrentFilterAsync();
            
            DataHelper.CopyIntoDictionary(userValues, RelationValues!, true);
            DataHelper.CopyIntoDictionary(userValues, UserValues);
            DataHelper.CopyIntoDictionary(userValues, filterValues);
            
            _formStateData = new FormStateData(defaultValues, userValues, PageState.List);
        }

        return _formStateData;
    }
    
    private async Task<HtmlBuilder> GetSettingsHtml()
    {
        var action = ConfigAction;
        var formData = await GetFormStateDataAsync();
        var isVisible = ExpressionsService.GetBoolValue(action.VisibleExpression, formData);
        
        if (!isVisible)
            return new HtmlBuilder(string.Empty);

        var modal = new JJModalDialog
        {
            Name = $"config-modal-{Name}",
            Size = ModalSize.Small,
            Title = StringLocalizer["Configure Grid"]
        };

        var btnOk = new JJLinkButton
        {
            Text = StringLocalizer["Ok"],
            IconClass = "fa fa-check",
            ShowAsButton = true,
            OnClientClick = Scripts.GetGridSettingsScript(ConfigAction, RelationValues)
        };
        modal.Buttons.Add(btnOk);

        var btnCancel = new JJLinkButton
        {
            Text = StringLocalizer["Cancel"],
            IconClass = "fa fa-times",
            ShowAsButton = true,
            OnClientClick = Scripts.GetCloseConfigUIScript()
        };
        modal.Buttons.Add(btnCancel);
        modal.Content = GridSettingsForm.GetHtmlBuilder(CanCustomPaging(), CurrentSettings);

        return modal.GetHtmlBuilder();
    }

    private bool CanCustomPaging()
    {
        if (PaginationType is GridPaginationType.Scroll)
            return false;
        
        if (!IsPagingEnabled())
            return false;
        
        if (CurrentSettings.RecordsPerPage % 5 != 0)
            return false;

        return CurrentSettings.RecordsPerPage <= 50;
    }

    private async ValueTask<HtmlBuilder> GetExportHtml()
    {
        var action = ExportAction;
        var formData = await GetFormStateDataAsync();
        var isVisible = ExpressionsService.GetBoolValue(action.VisibleExpression, formData);
        if (!isVisible)
            return new HtmlBuilder(string.Empty);

        var modal = new JJModalDialog
        {
            Name = $"data-exportation-modal-{Name}",
            Title = StringLocalizer["Export"],
            Size = ModalSize.Large
        };

        return modal.GetHtmlBuilder();
    }

    private async Task<HtmlBuilder> GetCaptionHtml()
    {
        var action = LegendAction;
        var formData = await GetFormStateDataAsync();
        var isVisible = ExpressionsService.GetBoolValue(action.VisibleExpression, formData);

        if (!isVisible)
            return new HtmlBuilder(string.Empty);

        var captionView = new GridCaptionView(action.Tooltip!,ComponentFactory.Controls.ComboBox, StringLocalizer)
        {
            Name = Name,
            ShowAsModal = true,
            FormElement = FormElement
        };
        
        return await captionView.GetHtmlBuilderAsync();
    }

    internal string GetFieldName(string fieldName, Dictionary<string, object?> row)
    {
        string name = "";
        foreach (var fpk in PrimaryKeyFields)
        {
            if (name.Length > 0)
                name += "_";
                
            if(row.TryGetValue(fpk.Name, out var fieldValue))
            {
                name += fieldValue?.ToString()
                    ?.Replace(" ", "_")
                    ?.Replace("'", "")
                    ?.Replace("\"", "");
            }
        }

        name += fieldName;

        return name;
    }


    public Dictionary<string, object> GetSelectedRowId()
    {
        var values = new Dictionary<string, object>();
        var currentRowValue = CurrentContext.HttpContext!.Request.GetFormValue($"grid-view-row-{Name}");

        if (string.IsNullOrEmpty(currentRowValue))
            return values;

        var decriptId = DataProtectionService.Unprotect(currentRowValue);
        var @params = HttpUtility.ParseQueryString(decriptId);

        foreach (string key in @params)
        {
            values.Add(key, @params[key]!);
        }

        return values;
    }

    private async Task<ComponentResult> GetExportationResult()
    {
        string expressionType = CurrentContext.HttpContext!.Request.Query["dataExportationOperation"].ToString();
        switch (expressionType)
        {
            case "showOptions":
                return await DataExportation.GetResultAsync();
            case "startProcess":
                {
                    try
                    {
                        // Null without a custom data source: the export job reads the entity repository page by page.
                        var customRows = await GetCustomExportRowsAsync();
                        var jobId = await ExportFileInBackground(customRows);
                        var html = new DataExportationLog(DataExportation).GetLoadingHtml();
                        html.AppendHiddenInput($"{Name}-export-job-id", jobId.ToString());
                        return new ContentComponentResult(html);
                    }
                    catch (Exception ex)
                    {
                        Logger.LogError(ex, "Error executing DataExportation.");
                        var errorMessage = StringLocalizer.GetExceptionMessage(ex);
                        var validationSummary =new JJValidationSummary();
                        validationSummary.Errors.Add(errorMessage);
                        validationSummary.Title = StringLocalizer["Error"];
                        return new ContentComponentResult(validationSummary.GetHtmlBuilder());
                    }
                }
            case "checkProgress":
                {
                if (!TryGetJobId(out var statusJobId))
                    return new JsonComponentResult(new { Message = StringLocalizer["Invalid background job identifier"], HasError = true });
                var dto = DataExportation.GetCurrentProgress(statusJobId);
                    return new JsonComponentResult(dto);
                }
            case "stopProcess":
                if (TryGetJobId(out var stopJobId))
                    DataExportation.Cancel(stopJobId);
                return new JsonComponentResult(new {});
        }

        return EmptyComponentResult.Value;
    }

    public async ValueTask<Guid> ExportFileInBackground(
        List<Dictionary<string, object?>>? rows = null)
    {
        return await DataExportation.ExportFileInBackground(await GetCurrentFilterAsync(), CurrentOrder, rows);
    }

    /// <summary>
    /// Returns every row of the custom data source for exportation,
    /// or null when the grid has no custom data source.
    /// </summary>
    /// <remarks>
    /// A custom data source is a <see cref="DataSource"/> assigned by the user
    /// or the data supplied by <see cref="OnDataLoadAsync"/> through <see cref="GridDataLoadEventArgs.DataSource"/>.
    /// </remarks>
    private async Task<List<Dictionary<string, object?>>?> GetCustomExportRowsAsync()
    {
        var result = await GetCustomDataSourceAsync(new EntityParameters
        {
            Filters = await GetCurrentFilterAsync(),
            OrderBy = CurrentOrder,
            RecordsPerPage = int.MaxValue,
            CurrentPage = 1
        });

        return result?.Data
            .Select(row => new Dictionary<string, object?>(row, StringComparer.OrdinalIgnoreCase))
            .ToList();
    }

    private bool TryGetJobId(out Guid jobId)
    {
        var value = CurrentContext.HttpContext?.Request.Query["jobId"].ToString();
        return Guid.TryParse(value, out jobId);
    }
    
    public async Task<List<Dictionary<string,object?>>?> GetDictionaryListAsync()
    {
        var filters = await GetCurrentFilterAsync();
        await SetDataSource(filters);

        return DataSource;
    }
    
    internal void InvalidateDataSource()
    {
        if (!IsUserSetDataSource)
            _dataSource = null;
    }

    private async Task SetDataSource(Dictionary<string, object?> filters)
    {
        if (DataSource == null && !IsUserSetDataSource)
        {
            var result = await GetDataSourceAsync(new EntityParameters
            {
                Filters = filters,
                OrderBy = CurrentOrder,
                RecordsPerPage = CurrentSettings.RecordsPerPage,
                CurrentPage = CurrentPage
            });
            _dataSource = result.Data;
            TotalOfRecords = result.TotalOfRecords;
            //Se estiver paginando e não retornar registros volta para pagina inicial
            if (CurrentPage > 1 && TotalOfRecords == 0)
            {
                CurrentPage = 1;
                result = await GetDataSourceAsync(new EntityParameters
                {
                    Filters = filters,
                    OrderBy = CurrentOrder,
                    RecordsPerPage = CurrentSettings.RecordsPerPage,
                    CurrentPage = CurrentPage
                });
                _dataSource = result.Data;
                TotalOfRecords = result.TotalOfRecords;
            }
        }
    }

    private async Task<DictionaryListResult> GetDataSourceAsync(EntityParameters parameters)
    {
        try
        {
            var customDataSource = await GetCustomDataSourceAsync(parameters);
            if (customDataSource is not null)
                return customDataSource;

            return await EntityRepository.GetDictionaryListResultAsync(FormElement, parameters);
        }
        catch (Exception ex)
        {
            Logger.LogGridViewDataSourceException(ex, FormElement.Name);
            throw;
        }
    }

    /// <summary>
    /// Returns the data of a <see cref="DataSource"/> assigned by the user or supplied by <see cref="OnDataLoadAsync"/>.
    /// Returns null when neither supplies data, which is the default for grids backed by the entity repository.
    /// </summary>
    private async Task<DictionaryListResult?> GetCustomDataSourceAsync(EntityParameters parameters)
    {
        if (IsUserSetDataSource && DataSource != null)
        {
            var sortedRows = parameters.OrderBy.Sort(DataSource);

            return new DictionaryListResult(sortedRows, sortedRows.Count);
        }

        if (OnDataLoadAsync == null)
            return null;

        var args = new GridDataLoadEventArgs
        {
            Filters = parameters.Filters,
            OrderBy = parameters.OrderBy,
            RecordsPerPage = parameters.RecordsPerPage,
            CurrentPage = parameters.CurrentPage,
        };

        await OnDataLoadAsync.Invoke(this, args);

        if (args.DataSource is null)
            return null;

        TotalOfRecords = args.TotalOfRecords;

        return new DictionaryListResult(args.DataSource, args.TotalOfRecords);
    }

    /// <remarks>
    /// Used with the <see cref="EnableEditMode"/> property
    /// </remarks>
    public async Task<List<Dictionary<string, object?>>?> GetGridValuesAsync(int recordsPerPage, int currentPage)
    {
        var result = await GetDataSourceAsync(new EntityParameters
        {
            Filters = await GetCurrentFilterAsync(),
            OrderBy = CurrentOrder,
            RecordsPerPage = recordsPerPage,
            CurrentPage = currentPage
        });

        return await GetGridValuesAsync(result.Data);
    }

    /// <remarks>
    /// Used with the EnableEditMode property
    /// </remarks>
    public async Task<List<Dictionary<string, object?>>?> GetGridValuesAsync(List<Dictionary<string,object?>>? loadedData = null)
    {
        if (loadedData == null)
        {
            loadedData = await GetDictionaryListAsync();
            if (loadedData == null)
                return null;
        }

        var gridValues = new List<Dictionary<string, object?>>();
        foreach (var row in loadedData)
        {
            string fieldName = GetFieldName("", row);
            var newValues = await FormValuesService.GetFormValuesWithMergedValuesAsync(FormElement, new FormStateData(row!, UserValues, PageState.List),
                AutoReloadFormFields, fieldName);
            gridValues.Add(newValues);
        }

        return gridValues;
    }

    /// <remarks>
    /// Used with the EnableMultiSelect property
    /// </remarks>
    public List<Dictionary<string, object>> GetSelectedGridValues()
    {
        var listValues = new List<Dictionary<string, object>>();

        if (!EnableMultiSelect)
            return listValues;

        var inputHidden = SelectedRowsId;
        if (inputHidden == null || string.IsNullOrEmpty(inputHidden))
            return listValues;

        var pkList = inputHidden.Split(',');

        var pkFields = PrimaryKeyFields;
        foreach (var pk in pkList)
        {
            var values = new Dictionary<string, object>();
            var descriptval = DataProtectionService.Unprotect(pk);
            string[] ids = descriptval.Split(';');
            for (var i = 0; i < pkFields.Count; i++)
            {
                values.Add(pkFields[i].Name, ids[i]);
            }

            values.Add("INTERNALPK", descriptval);
            listValues.Add(values);
        }

        return listValues;
    }

    public void ClearSelectedGridValues()
    {
        SelectedRowsId = string.Empty;
    }

    private async Task<string> GetEncryptedSelectedRowsAsync()
    {
        var result = await GetDataSourceAsync(new EntityParameters
        {
            RecordsPerPage = int.MaxValue,
            CurrentPage = 1,
            OrderBy = CurrentOrder,
            Filters = await GetCurrentFilterAsync()
        });
        var selectedKeys = new StringBuilder();
        var hasVal = false;
        foreach (var row in result.Data)
        {
            if (!hasVal)
                hasVal = true;
            else
                selectedKeys.Append(',');

            string values = DataHelper.ParsePkValues(FormElement, row, ';');
            selectedKeys.Append((string?)DataProtectionService.Protect(values));
        }

        return selectedKeys.ToString();
    }
    
    /// <summary>
    /// Validate the values and returns a <see cref="Dictionary{TKey,TValue}"/> with the errors.
    /// </summary>
    /// <returns>
    /// TKey = Field name with the line.
    /// TValue = Error message.
    /// </returns>
    public Dictionary<string, string> ValidateGridFields(List<Dictionary<string, object?>> values)
    {
        var errors = new Dictionary<string, string>();
        var line = 0;
        foreach (var row in values)
        {
            line++;
            var formData = new FormStateData(row, UserValues, PageState.List);
            foreach (var field in FormElement.Fields)
            {
                var enabled = ExpressionsService.GetBoolValue(field.EnableExpression, formData);
                var visible = ExpressionsService.GetBoolValue(field.VisibleExpression, formData);
                if (enabled && visible && field.DataBehavior is not FieldBehavior.ViewOnly)
                {
                    string? val = string.Empty;
                    if (row[field.Name] != null)
                        val = row[field.Name]?.ToString();

                    var fieldName = GetFieldName(field.Name, row);
                    var err = _fieldValidationService.ValidateField(field, val);
                    if (!string.IsNullOrEmpty(err))
                    {
                        var errorMessage = $"{StringLocalizer["Line"]} {line}: {err}";
                        errors.Add(fieldName, errorMessage);
                    }
                }
            }
        }

        return errors;
    }

    internal bool IsPagingEnabled()
    {
        return !(
            !ShowPaging 
            || CurrentPage == 0 
            || CurrentSettings.RecordsPerPage == 0 
            || TotalOfRecords == 0);
    }

    public void AddToolbarAction(SqlCommandAction action)
    {
        ValidateAction(action);
        ToolbarActions.Add(action);
    }

    public void AddToolbarAction(UrlRedirectAction action)
    {
        ValidateAction(action);
        ToolbarActions.Add(action);
    }

    public void AddToolbarAction(InternalAction action)
    {
        ValidateAction(action);
        ToolbarActions.Add(action);
    }

    public void AddToolbarAction(ScriptAction action)
    {
        ValidateAction(action);
        ToolbarActions.Add(action);
    }

    /// <summary>
    /// Remove a custom button in the grid.
    /// </summary>
    ///<remarks>
    /// Only actions of types ScriptAction, UrlRedirectAction or InternalAction can be removed
    ///</remarks>
    public void RemoveToolBarAction(string actionName)
    {
        if (string.IsNullOrEmpty(actionName))
            throw new ArgumentNullException(nameof(actionName));

        var action = ToolbarActions.First(x => x.Name.Equals(actionName));

        switch (action)
        {
            case null:
                throw new ArgumentException(StringLocalizer["Action {0} not found", actionName]);
            case ScriptAction or UrlRedirectAction or InternalAction:
                ToolbarActions.Remove(action);
                break;
            default:
                throw new ArgumentException("This action can not be removed");
        }
    }

    public void AddGridAction(SqlCommandAction action)
    {
        ValidateAction(action);
        TableActions.Add(action);
    }

    public void AddGridAction(UrlRedirectAction action)
    {
        ValidateAction(action);
        TableActions.Add(action);
    }

    public void AddGridAction(InternalAction action)
    {
        ValidateAction(action);
        TableActions.Add(action);
    }

    public void AddGridAction(ScriptAction action)
    {
        ValidateAction(action);
        TableActions.Add(action);
    }

    /// <summary>
    /// Remove custom button from grid.
    /// </summary>
    /// <remarks>
    /// Only actions of types ScriptAction, UrlRedirectAction or InternalAction
    /// can be removed
    /// </remarks>
    public void RemoveGridAction(string actionName)
    {
        if (string.IsNullOrEmpty(actionName))
            throw new ArgumentNullException(nameof(actionName));

        var action = TableActions.First(x => x.Name.Equals(actionName));
        switch (action)
        {
            case null:
                throw new ArgumentException(StringLocalizer["Action {0} not found", actionName]);
            case ScriptAction or UrlRedirectAction or InternalAction:
                TableActions.Remove(action);
                break;
            default:
                throw new ArgumentException("This action can not be removed");
        }
    }

    public BasicAction GetToolBarAction(string actionName)
    {
        return ToolbarActions.First(x => x.Name.Equals(actionName));
    }

    public BasicAction GetGridAction(string actionName)
    {
        return TableActions.First(x => x.Name.Equals(actionName));
    }

    /// <summary>
    /// Verify if an action is valid, else, throws an exception.
    /// </summary>
    private static void ValidateAction(BasicAction action)
    {
        if (action == null)
            throw new ArgumentNullException(nameof(action));

        if (string.IsNullOrEmpty(action.Name))
            throw new ArgumentException("Property name action is not valid");
    }
    
    public void SetGridOptions(GridUI options) => FormElement.Options.Grid = options;

    public bool IsExportPost()
    {
        var request = CurrentContext.HttpContext!.Request.GetValue;
        var operation = request("dataExportationOperation");
        var gridViewName = request("gridViewName");
        return "startProcess".Equals(operation) && Name.Equals(gridViewName);
    }
    
    public void SetUserValues(string key, string value)
    {
        UserValues[key] = value;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal bool HasAction() => CurrentActionMap is not null;

    public ActionContext GetActionContext(BasicAction basicAction, FormStateData formStateData)
    {
        return new ActionContext
        {
            Action = basicAction,
            FormElement = FormElement,
            FormStateData = formStateData,
            ParentComponentName = Name
        };
    }
}
