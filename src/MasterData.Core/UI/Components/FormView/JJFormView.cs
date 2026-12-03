
// ReSharper disable UnusedMember.Global
// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable EventNeverSubscribedTo.Global

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using JJConsulting.FontAwesome;
using JJConsulting.Html;
using JJConsulting.Html.Bootstrap.Components;
using JJConsulting.Html.Bootstrap.Extensions;
using JJConsulting.Html.Bootstrap.Models;
using JJConsulting.Html.Extensions;
using JJMasterData.Commons;
using JJMasterData.Commons.Background;
using JJMasterData.Commons.Data.Entity.Models;
using JJMasterData.Commons.Data.Entity.Repository.Abstractions;
using JJMasterData.Commons.Exceptions;
using JJMasterData.Commons.Security;
using JJMasterData.Commons.Tasks;
using JJMasterData.Core.Configuration.Options;
using JJMasterData.Core.DataDictionary.Models;
using JJMasterData.Core.DataDictionary.Models.Actions;
using JJMasterData.Core.DataDictionary.Services;
using JJMasterData.Core.DataManager;
using JJMasterData.Core.DataManager.Expressions;
using JJMasterData.Core.DataManager.Models;
using JJMasterData.Core.DataManager.Services;
using JJMasterData.Core.Events.Abstractions;
using JJMasterData.Core.Events.Args;
using JJMasterData.Core.Logging;
using JJMasterData.Core.UI.Events.Args;

using JJMasterData.Core.UI.Routing;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
namespace JJMasterData.Core.UI.Components;

/// <summary>
/// Represents a CRUD.
/// </summary>
/// <example>
/// Use <c>GetResultAsync()</c> to render the CRUD form and obtain its HTML result.
/// </example>
public class JJFormView : AsyncComponent
{
    #region "Events"

    public event AsyncEventHandler<FormBeforeActionEventArgs>? OnBeforeImportAsync
    {
        add
        {
            _formService.OnBeforeImportAsync += value;
            DataImportation.OnBeforeImportAsync += value;
        }
        remove
        {
            _formService.OnBeforeImportAsync -= value;
            DataImportation.OnBeforeImportAsync -= value;
        }
    }

    public event AsyncEventHandler<FormBeforeActionEventArgs>? OnBeforeInsertAsync
    {
        add => _formService.OnBeforeInsertAsync += value;
        remove => _formService.OnBeforeInsertAsync -= value;
    }

    public event AsyncEventHandler<FormBeforeActionEventArgs>? OnBeforeUpdateAsync
    {
        add => _formService.OnBeforeUpdateAsync += value;
        remove => _formService.OnBeforeUpdateAsync -= value;
    }

    public event AsyncEventHandler<FormBeforeActionEventArgs>? OnBeforeDeleteAsync
    {
        add => _formService.OnBeforeDeleteAsync += value;
        remove => _formService.OnBeforeDeleteAsync -= value;
    }

    public event AsyncEventHandler<FormAfterActionEventArgs>? OnAfterInsertAsync
    {
        add
        {
            _formService.OnAfterInsertAsync += value;
            DataImportation.OnAfterInsertAsync += value;
        }
        remove
        {
            _formService.OnAfterInsertAsync -= value;
            DataImportation.OnAfterInsertAsync -= value;
        }
    }

    public event AsyncEventHandler<FormAfterActionEventArgs>? OnAfterUpdateAsync
    {
        add
        {
            _formService.OnAfterUpdateAsync += value;
            DataImportation.OnAfterUpdateAsync += value;
        }
        remove
        {
            _formService.OnAfterUpdateAsync -= value;
            DataImportation.OnAfterUpdateAsync -= value;
        }
    }

    public event AsyncEventHandler<FormAfterActionEventArgs>? OnAfterDeleteAsync
    {
        add
        {
            _formService.OnAfterDeleteAsync += value;
            DataImportation.OnAfterDeleteAsync += value;
        }
        remove
        {
            _formService.OnAfterDeleteAsync -= value;
            DataImportation.OnAfterDeleteAsync -= value;
        }
    }

    #endregion

    #region "Fields"

    private JJDataPanel? _dataPanel;
    private JJFormView? _insertSelectionFormView;
    private ActionMap? _currentActionMap;
    private PageState? _pageState;
    private FormStateData? _formStateData;
    private bool _isCustomCurrentAction;
    private RelationshipType? _relationshipType;
    private InternalAction? _internalAction;
    private JJFormView? _internalActionParent;
    private bool _returnedToInternalActionParent;

    private readonly FormValuesService _formValuesService;
    private readonly FieldValuesService _fieldValuesService;
    private readonly HtmlTemplateActionService _htmlTemplateService;
    private readonly IEnumerable<IPluginHandler> _pluginHandlers;
    private readonly MasterDataCoreOptions _options;
    private readonly ILogger<JJFormView> _logger;
    private readonly DataDictionaryService _dataDictionaryService;
    private readonly IMasterDataUser _masterDataUser;
    private readonly FormService _formService;
    private readonly UploadViewManager _uploadViewManager;

    #endregion

    #region "Properties"

    public Dictionary<string, object?> UserValues { get; set; } = new(StringComparer.InvariantCulture);
    
    private JJAuditLogView AuditLogView
    {
        get
        {
            if (field != null)
                return field;

            field = ComponentFactory.AuditLog.Create(FormElement);
            field.FormElement.ParentName =
                RouteContext.ParentElementName ?? FormElement.ParentName ?? FormElement.Name;

            return field;
        }
    }

    /// <summary>
    /// Url used after the events of Insert/Update/Delete
    /// </summary>
    private string? UrlRedirect { get; set; }


    /// <summary>
    /// Id of the current user.
    /// </summary>
    /// <remarks>
    /// If the value is null, the value is recovered at UserValues or HttpContext.
    /// </remarks>
    private string? UserId => _masterDataUser.Id;

    /// <summary>
    /// Configurações de importação
    /// </summary>
    public JJDataImportation DataImportation
    {
        get
        {
            if (field != null)
                return field;

            field = GridView.DataImportation;
            field.RelationValues = RelationValues;

            return field;
        }
    }

    public JJDataPanel DataPanel
    {
        get
        {
            if (_dataPanel == null)
            {
                _dataPanel = ComponentFactory.DataPanel.Create(FormElement);
                _dataPanel.AutoReloadFormFields = _dataPanel.PageState is not PageState.View || IsInsertAtGridView;
                _dataPanel.UserValues = UserValues;
                _dataPanel.RenderPanelGroup = true;

                if (IsInsertAtGridView)
                {
                    _dataPanel.Name += "_insert";
                    _dataPanel.FieldNamePrefix = "insert_";
                }

                if (IsChildFormView || IsInternalActionFormView)
                    _dataPanel.FieldNamePrefix += $"{Name}_";

                _dataPanel.ParentComponentName = Name;
                _dataPanel.FormUI = FormElement.Options.Form;

                DataHelper.CopyIntoDictionary(_dataPanel.UserValues, RelationValues!);
            }

            return _dataPanel;
        }
    }

    /// <summary>
    /// Values to be replaced by relationship.
    /// If the field name exists in the relationship, the value will be replaced
    /// </summary>
    /// <remarks>
    /// Key = Field name, Value=Field value
    /// </remarks>
    public Dictionary<string, object> RelationValues
    {
        get
        {
            if (field.Count == 0)
            {
                field = GetRelationValuesFromForm();
            }

            return field;
        }
        set
        {
            field = value;
            GridView.RelationValues = field;
        }
    } = new();

    public FormElement FormElement { get; }

    public JJGridView GridView
    {
        get
        {
            if (field is not null)
                return field;

            field = ComponentFactory.GridView.Create(FormElement);
            field.Name = Name;
            field.ParentComponentName = Name;
            field.FormElement = FormElement;
            field.UserValues = UserValues;
            field.ShowTitle = ShowTitle;
            field.TitleActions = TitleActions;

            if (field.InsertAction.InsertActionLocation is InsertActionLocation.AboveGrid)
                field.OnBeforeTableRenderAsync += RenderInsertActionAtGrid;

            if (field.InsertAction.InsertActionLocation is InsertActionLocation.BelowGrid)
                field.OnAfterTableRenderAsync += RenderInsertActionAtGrid;

            return field;
        }
    }

    private async ValueTask RenderInsertActionAtGrid(object _, GridRenderEventArgs args)
    {
        var insertAction = GridView.InsertAction;
        var formStateData = await GridView.GetFormStateDataAsync();
        var insertActionVisible = ExpressionsService.GetBoolValue(insertAction.VisibleExpression, formStateData);
        var insertActionEnabled = ExpressionsService.GetBoolValue(insertAction.EnableExpression, formStateData);
        if (!insertActionVisible || !insertActionEnabled)
            return;

        DataPanel.PageState = PageState.Insert;

        var values = new Dictionary<string, object?>(formStateData.Values, StringComparer.InvariantCultureIgnoreCase);

        DataHelper.CopyIntoDictionary(values, formStateData.UserValues);
        
        var result = await GetFormResult(values, DataPanel.Errors, PageState.Insert, true);

        if (result is HtmlComponentResult htmlComponentResult)
            args.HtmlBuilder.Append(htmlComponentResult.HtmlBuilder);

        if (CurrentAction is SaveAction && PageState == PageState.List && DataPanel.Errors.Count is 0)
            AppendInsertSuccessAlert(args.HtmlBuilder);
    }

    public PageState PageState
    {
        get
        {
            if (_pageState is null && CurrentContext.HttpContext!.Request.HasFormContentType &&
                CurrentContext.HttpContext!.Request.Form.TryGetValue($"form-view-page-state-{Name}", out var formPageState))
            {
                _pageState = (PageState)int.Parse(formPageState.ToString());
            }

            if (_pageState is null &&
                CurrentContext.HttpContext!.Request.Query.TryGetValue($"{FormElement.Name}_PageState",
                    out var queryStringPageState))
            {
                if (Enum.TryParse(queryStringPageState, ignoreCase: true, out PageState pageState))
                    _pageState = pageState;
            }

            return _pageState ?? PageState.List;
        }
        internal set => _pageState = value;
    }

    internal ActionMap? CurrentActionMap
    {
        get
        {
            if (_currentActionMap != null || _isCustomCurrentAction)
                return _currentActionMap;
            
            var encryptedActionMap = CurrentContext.HttpContext!.Request.GetFormValue($"current-action-map-{Name}");
            if (string.IsNullOrEmpty(encryptedActionMap))
                return null;

            _currentActionMap = DataProtectionService.UnprotectActionMap(encryptedActionMap);

            return _currentActionMap;
        }
        set
        {
            _isCustomCurrentAction = true;
            _currentActionMap = value;
        }
    }

    internal BasicAction? CurrentAction
    {
        get
        {
            if (field != null || _isCustomCurrentAction)
                return field;

            if (CurrentActionMap is null)
                return null;

            field = CurrentActionMap.GetAction(FormElement);
            return field;
        }
        private set;
    }

    public RouteContext RouteContext
    {
        get
        {
            if (field != null)
                return field;

            var factory = new RouteContextFactory(CurrentContext, DataProtectionService);
            field = factory.Create();

            return field;
        }
    }

    public bool ShowTitle { get; set; }

    public List<TitleAction>? TitleActions { get; set; }

    internal ComponentContext ComponentContext => RouteContext.IsCurrentFormElement(FormElement.Name)
        ? RouteContext.ComponentContext
        : default;

    internal FormViewScripts Scripts => field ??= new(this);

    internal bool IsInternalActionFormView => _internalAction is not null;

    internal bool IsChildFormView => RelationshipType is not RelationshipType.Parent;

    internal RelationshipType RelationshipType
    {
        get
        {
            if (_relationshipType is null &&
                CurrentContext.HttpContext!.Request.HasFormContentType &&
                CurrentContext.HttpContext!.Request.Form.TryGetValue($"form-view-relationship-type-{Name}",
                    out var relationshipType))
                _relationshipType = (RelationshipType)int.Parse(relationshipType.ToString());

            return _relationshipType ?? RelationshipType.Parent;
        }
        set => _relationshipType = value;
    }

    internal bool IsInsertAtGridView => PageState is PageState.List &&
                                        FormElement.Options.GridToolbarActions.InsertAction.ShowOpenedAtGrid;

    internal IHttpContextAccessor CurrentContext { get; }
    internal IFormCollection FormValues => CurrentContext.HttpContext!.Request.Form;
    internal DataProtectionService DataProtectionService { get; }
    internal IComponentFactory ComponentFactory { get; }
    internal IEntityRepository EntityRepository { get; }
    internal ExpressionsService ExpressionsService { get; }
    
    internal IStringLocalizer<MasterDataResources> Localizer { get; }

    #endregion

    #region "Constructors"

    public JJFormView(
        FormElement formElement,
        IHttpContextAccessor currentContext,
        IMasterDataUser masterDataUser,
        IEntityRepository entityRepository,
        DataDictionaryService dataDictionaryService,
        FormService formService,
        DataProtectionService dataProtectionService,
        FormValuesService formValuesService,
        FieldValuesService fieldValuesService,
        ExpressionsService expressionsService,
        HtmlTemplateActionService htmlTemplateService,
        IEnumerable<IPluginHandler> pluginHandlers,
        UploadViewManager uploadViewManager,
        IOptionsSnapshot<MasterDataCoreOptions> options,
        IStringLocalizer<MasterDataResources> stringLocalizer,
        ILogger<JJFormView> logger,
        IComponentFactory componentFactory)
    {
        Name = formElement.Name.ToLowerInvariant();
        FormElement = formElement;
        ShowTitle = formElement.Options.Grid.ShowTitle;

        CurrentContext = currentContext;
        EntityRepository = entityRepository;
        DataProtectionService = dataProtectionService;
        ExpressionsService = expressionsService;
        ComponentFactory = componentFactory;
        Localizer = stringLocalizer;
        
        _masterDataUser = masterDataUser;
        _formService = formService;
        _formValuesService = formValuesService;
        _fieldValuesService = fieldValuesService;
        _htmlTemplateService = htmlTemplateService;
        _pluginHandlers = pluginHandlers;
        _uploadViewManager = uploadViewManager;
        _options = options.Value;
        _logger = logger;
        _dataDictionaryService = dataDictionaryService;
    }

    #endregion

    protected override async Task<ComponentResult> BuildResultAsync()
    {
        using (_logger.BeginFormElementScope(FormElement))
        {
            if (!RouteContext.CanRender(FormElement))
                return EmptyComponentResult.Value;

            if (RouteContext.IsCurrentFormElement(FormElement.Name))
                return await GetFormResultAsync();

            if (RouteContext.ElementName == _options.AuditLogTableName)
                return await AuditLogView.GetResultAsync();

            var childFormView = await GetChildFormView();

            return await childFormView.GetFormResultAsync();
        }
    }

    private async Task<JJFormView> GetChildFormView()
    {
        if (CurrentAction is InternalAction internalAction)
            return await CreateInternalActionFormView(internalAction);

        var childFormView = await ComponentFactory.FormView.CreateAsync(RouteContext.ElementName!);


        childFormView.FormElement.ParentName = RouteContext.ParentElementName;
        childFormView.UserValues = UserValues;
        childFormView.RelationValues = childFormView.GetRelationValuesFromForm();

        var isInsertSelection = PageState is PageState.Insert &&
                                GridView.ToolbarActions.InsertAction.ElementNameToSelect ==
                                childFormView.FormElement.Name;

        childFormView.ShowTitle = isInsertSelection;

        var panelState = DataPanel.PageState;

        if (PageState is PageState.View || panelState is PageState.Insert || panelState is PageState.Update)
            childFormView.DisableActionsAtViewMode();

        if (!isInsertSelection)
            return childFormView;

        childFormView.GridView.TableActions.Add(new InsertSelectionAction());
        childFormView.GridView.ToolbarActions.Add(GetInsertSelectionBackAction());
        childFormView.GridView.OnRenderAction += InsertSelectionOnRenderAction;

        return childFormView;
    }


    internal async Task<ComponentResult> GetFormResultAsync()
    {
        switch (ComponentContext)
        {
            case ComponentContext.TextFileUploadView:
            case ComponentContext.TextFileFileUpload:
            case ComponentContext.SearchBox:
            case ComponentContext.LookupDescription:
            case ComponentContext.Hierarchy:
                return await DataPanel.GetResultAsync();
            case ComponentContext.UrlRedirect:
                return await DataPanel.GetUrlRedirectResult(CurrentActionMap!);
            case ComponentContext.DataPanelReload:
                return await GetReloadPanelResultAsync();
            case ComponentContext.DataExportation:
            case ComponentContext.GridViewReload:
            case ComponentContext.GridViewScrollPagination:
            case ComponentContext.GridViewFilterReload:
            case ComponentContext.SearchBoxFilter:
            case ComponentContext.HierarchyFilter:
                return await GetGridViewResult();
            case ComponentContext.DownloadFile:
                return await ComponentFactory.Downloader.Create().GetDownloadResultAsync();
            case ComponentContext.AuditLogView:
                return await AuditLogView.GetResultAsync();
            case ComponentContext.DataImportation or ComponentContext.DataImportationFileUpload:
                return await GetImportationResult();
            case ComponentContext.InsertSelection:
                return await GetInsertSelectionResult();
            default:
                return await GetFormActionResult();
        }
    }

    internal async Task<ComponentResult> GetReloadPanelResultAsync()
    {
        var filter = GridView.GetSelectedRowId();
        Dictionary<string, object?>? values;
        if (filter is { Count: > 0 })
            values = await EntityRepository.GetFieldsAsync(FormElement, filter);
        else
            values = await GetFormValuesAsync();

        var fieldName = CurrentContext.HttpContext!.Request.Query["fieldName"];

            var field = FormElement.Fields[fieldName!];

        var scripts = new HtmlBuilder();

        var formStateData = new FormStateData(values, UserValues, PageState);

        foreach (var action in field.Actions)
        {
            if (action is not PluginFieldAction { TriggerOnChange: true } pluginAction)
                continue;

            var result = await GetPluginActionResult(pluginAction, formStateData, fieldName);

            DataPanel.AutoReloadFormFields = false;

            if (result.JsCallback is not null)
                scripts.AppendScript(result.JsCallback);
        }

        DataPanel.Values = values;

        var dataPanelResult = await DataPanel.GetResultAsync();

        if (dataPanelResult is HtmlComponentResult htmlComponentResult)
        {
            htmlComponentResult.HtmlBuilder.Append(scripts);
        }

        return dataPanelResult;
    }

    private async Task<ComponentResult> GetGridSaveActionResult()
    {
        var gridValues = await GridView.GetGridValuesAsync();
        
        var errors = GridView.ValidateGridFields(gridValues!);

        if (errors.Count > 0)
        {
            SetGridErrors(errors);

            return await GridView.GetResultAsync();
        }
        
        foreach (var values in gridValues!)
        {
            var updateErrors = await UpdateFormValuesAsync(values);

            if (updateErrors.Count > 0)
            {
                SetGridErrors(updateErrors);
            }
        }

        GridView.InvalidateDataSource();
        return await GridView.GetResultAsync();
    }

    private void SetGridErrors(Dictionary<string, string> errors)
    {
        GridView.Errors = errors;

        SetCurrentActionAsEditMode();

        SetEditMode();
    }

    private void SetCurrentActionAsEditMode()
    {
        var gridEditAction = FormElement.Options.GridToolbarActions.GridEditAction;
        CurrentActionMap = new ActionMap
        {
            ElementName = FormElement.Name,
            ActionName = gridEditAction.Name,
            ActionSource = ActionSource.GridToolbar
        };
    }

    private async Task<ComponentResult> GetSaveActionResult()
    {
        var insertAction = GridView.ToolbarActions.InsertAction;
        var values = await GetFormValuesAsync();

        Dictionary<string, string> errors;
        if (PageState is PageState.Insert || IsInsertAtGridView)
        {
            errors = await InsertFormValuesAsync(values);
        }
        else
            errors = await UpdateFormValuesAsync(values);

        DataPanel.Errors = errors;

        if (errors.Count != 0 && (!IsInsertAtGridView || IsInternalActionFormView))
            return await GetFormResult(values, errors, PageState, true);

        if (_internalAction is not null)
            return await CompleteInternalActionAsync();

        if (!string.IsNullOrEmpty(UrlRedirect))
        {
            CurrentActionMap = null;
            return new RedirectComponentResult(UrlRedirect!);
        }

        if (PageState is PageState.Insert && insertAction.ReopenForm)
        {
            var formResult =
                await GetFormResult(new Dictionary<string, object?>(RelationValues!), PageState.Insert, false);

            if (formResult is HtmlComponentResult htmlComponent)
            {
                AppendInsertSuccessAlert(htmlComponent.HtmlBuilder);

                return htmlComponent;
            }

            return formResult;
        }

        var isAtRelationship =
            IsChildFormView && RelationshipType is not RelationshipType.OneToMany ||
            (ContainsRelationshipLayout(new FormStateData(values, PageState)) && DataPanel.ContainsPanelState());

        if (isAtRelationship)
        {
            DataPanel.PageState = PageState.View;
            return await GetFormResult(values, PageState.View, false);
        }

        if (PageState is PageState.Insert)
        {
            var visibleRelationships = GetVisibleRelationships(values, PageState.Update);

            if (visibleRelationships.Count > 0 && visibleRelationships.Any(r => !r.IsParent))
            {
                DataPanel.PageState = PageState.View;
                PageState = PageState.Update;
                return await GetFormResult(values, PageState.View, false);
            }
        }

        if (DataPanel.IsAtModal)
            return CloseModal();

        PageState = PageState.List;
        CurrentActionMap = null;

        return await GridView.GetResultAsync();
    }

    private static JsonComponentResult CloseModal() => new(new { closeModal = true });

    private void AppendInsertSuccessAlert(HtmlBuilder htmlBuilder)
    {
        var alert = new JJAlert
        {
            Name = $"insert-alert-{Name}",
            Color = BootstrapColor.Success,
            Title = Localizer[GridView.InsertAction.SuccessMessage],
            ShowIcon = true,
            Icon = FontAwesomeIcon.CheckCircleO
        };

        htmlBuilder.Append(HtmlTag.Div, div =>
        {
            div.WithAttribute("id", $"insert-alert-div-{Name}")
                .WithCssClass("fade-out")
                .AppendComponent(alert);
        });
        htmlBuilder.AppendScript(Scripts.GetShowInsertSuccessScript());
    }

    private async Task<ComponentResult> GetCancelActionResult()
    {
        _ = _uploadViewManager.ClearTemporaryFilesAsync(FormElement);

        if (_internalAction is not null)
            return await CompleteInternalActionAsync();

        PageState = PageState.List;

        return await GridView.GetResultAsync();
    }

    private Task<ComponentResult> GetBackActionResult()
    {
        if (_internalAction is not null)
            return CompleteInternalActionAsync();

        PageState = PageState.List;
        return GridView.GetResultAsync();
    }

    private async Task<ComponentResult> GetFormActionResult()
    {
        if (CurrentAction is InternalAction internalAction)
            return await GetInternalActionResult(internalAction);

        var result = CurrentAction switch
        {
            ViewAction => await GetViewResult(),
            EditAction => await GetUpdateResult(),
            InsertAction => await GetInsertResult(),
            AuditLogFormToolbarAction or AuditLogGridToolbarAction => await GetAuditLogResult(),
            DeleteAction => await GetDeleteResult(),
            SaveAction => await GetSaveActionResult(),
            GridSaveAction => await GetGridSaveActionResult(),
            BackAction => await GetBackActionResult(),
            CancelAction => await GetCancelActionResult(),
            SqlCommandAction sqlCommandAction => await GetSqlCommandActionResult(sqlCommandAction),
            HtmlTemplateAction htmlTemplateAction => await GetHtmlTemplateActionResult(htmlTemplateAction),
            PluginAction pluginAction => await GetPluginActionResult(pluginAction),
            _ => await GetDefaultResult()
        };

        if (_returnedToInternalActionParent || result is not HtmlComponentResult htmlComponent)
            return result;

        var html = htmlComponent.HtmlBuilder;

        html.WithNameAndId(Name);

        if (_internalAction?.ElementRedirect is { ViewType: RelationshipViewType.List, ShowAsModal: false } &&
            PageState is PageState.List)
            html.AppendComponent(await GetFormToolbarAsync([new BackAction { VisibleExpression = "val:1" }]));

        AppendFormViewHiddenInputs(html);

        if (ComponentContext is ComponentContext.FormViewReload)
        {
            return new ContentComponentResult(html);
        }

        return result;
    }

    private void AppendFormViewHiddenInputs(HtmlBuilder html)
    {
        if (_internalAction is not null ||
            (CurrentAction is not IModalAction { ShowAsModal: true } && (_dataPanel is null || !DataPanel.IsAtModal)))
        {
            html.AppendHiddenInput($"form-view-page-state-{Name}", ((int)PageState).ToString());

            html.AppendHiddenInput($"form-view-relationship-type-{Name}", ((int)RelationshipType).ToString());
            
            html.AppendHiddenInput($"current-action-map-{Name}",
                DataProtectionService.ProtectObject(CurrentActionMap));
            html.AppendHiddenInput($"form-view-relation-values-{FormElement.Name}",
                DataProtectionService.ProtectObject(RelationValues));
            html.AppendHiddenInput($"form-view-route-context-{Name}",
                DataProtectionService.ProtectObject(RouteContext.FromFormElement(FormElement,
                    ComponentContext.FormViewReload)));
        }
    }

    private async Task<ComponentResult> CompleteInternalActionAsync()
    {
        var redirect = _internalAction!.ElementRedirect;
        if (redirect.ViewType is RelationshipViewType.List && PageState is not PageState.List)
        {
            if (DataPanel.IsAtModal && !redirect.ShowAsModal)
                return CloseModal();

            CurrentActionMap = null;
            CurrentAction = null;
            PageState = PageState.List;
            DataPanel.IsAtModal = redirect.ShowAsModal;
            _formStateData = null;

            return await GetGridViewResult();
        }

        if (redirect.ShowAsModal)
            return CloseModal();

        var parent = _internalActionParent!;
        if (ComponentContext is not ComponentContext.RenderComponent)
            return new JsonComponentResult(new { jsCallback = parent.Scripts.GetSetPageStateScript(PageState.List) });

        _returnedToInternalActionParent = true;
        parent.CurrentActionMap = null;
        parent.CurrentAction = null;
        parent.PageState = PageState.List;
        return await parent.GetFormResultAsync();
    }

    private async Task<JJFormView> CreateInternalActionFormView(InternalAction action)
    {
        var redirect = action.ElementRedirect;
        var child = await ComponentFactory.FormView.CreateAsync(redirect.ElementNameRedirect);
        child._internalAction = action;
        child._internalActionParent = this;
        child.FormElement.ParentName = FormElement.ParentName ?? FormElement.Name;
        child.ShowTitle = action.ShowTitle;
        child.UserValues = new Dictionary<string, object?>(UserValues);
        if (UserId is not null)
            child.UserValues["USERID"] = UserId;

        var selectedRows = GridView.GetSelectedGridValues();
        if (selectedRows.Count > 0)
            child.UserValues["MultiselectValues"] = string.Join(',',
                selectedRows.Select(row => row["INTERNALPK"]).Distinct());

        // Subsequent requests use the child's own state and actions.
        if (!string.IsNullOrEmpty(CurrentContext.HttpContext!.Request.GetFormValue($"form-view-page-state-{child.Name}")))
        {
            child.RelationValues = child.GetRelationValuesFromForm();
            return child;
        }

        child.CurrentActionMap = null;
        FormStateData state;
        if (CurrentActionMap is { ActionSource: ActionSource.GridTable, PkFieldValues.Count: > 0 })
        {
            var filters = new Dictionary<string, object?>(await GridView.GetCurrentFilterAsync(),
                StringComparer.InvariantCultureIgnoreCase);
            DataHelper.CopyIntoDictionary(filters, CurrentActionMap.PkFieldValues!, true);
            
            var row = await EntityRepository.GetFieldsAsync(FormElement, filters!);
            if (row.Count == 0)
                throw new JJMasterDataException(
                    $"No database values were returned for internal action '{action.Name}'. Element: {FormElement.Name}.");

            state = new FormStateData(row, UserValues, PageState);
        }
        else
        {
            state = await GetFormStateDataAsync();
        }
        var values = new Dictionary<string, object>(StringComparer.InvariantCultureIgnoreCase);
        foreach (var field in redirect.RelationFields)
        {
            if ((state.Values.TryGetValue(field.InternalField, out var value) ||
                 state.UserValues?.TryGetValue(field.InternalField, out value) == true) && value is not null)
                values[field.RedirectField] = value;
        }

        child.RelationValues = values;
        child.PageState = redirect.ViewType switch
        {
            RelationshipViewType.Insert => PageState.Insert,
            RelationshipViewType.Update => PageState.Update,
            RelationshipViewType.View => PageState.View,
            _ => PageState.List
        };

        child.DataPanel.PageState = child.PageState;
        child.DataPanel.AutoReloadFormFields = false;

        if (child.PageState is PageState.Update or PageState.View)
        {
            if (values.Count == 0)
                throw new JJMasterDataException(
                    $"No relation values were found for internal action '{action.Name}'. Element: {child.FormElement.Name}.");

            await child.DataPanel.LoadValuesFromPkAsync(values);
        }

        DataHelper.CopyIntoDictionary(child.DataPanel.Values, values!);
        return child;
    }

    private async Task<ComponentResult> GetInternalActionResult(InternalAction action)
    {
        var child = await CreateInternalActionFormView(action);
        var result = await child.GetFormResultAsync();
        if (child._returnedToInternalActionParent || result is not HtmlComponentResult content)
            return result;

        if (action.ElementRedirect.ShowAsModal)
            return new ContentComponentResult(content.HtmlBuilder);

        var html = new HtmlBuilder(HtmlTag.Div).WithNameAndId(Name);
        html.Append(content.HtmlBuilder);
        AppendFormViewHiddenInputs(html);
        return ComponentContext is ComponentContext.FormViewReload
            ? new ContentComponentResult(html)
            : new RenderedComponentResult(html);
    }

    private async Task<ComponentResult> GetHtmlTemplateActionResult(HtmlTemplateAction htmlTemplateAction)
    {
        var html = await _htmlTemplateService.RenderTemplate(
            htmlTemplateAction,
            FormElement.ConnectionId,
            CurrentActionMap!.PkFieldValues);

        return new ContentComponentResult(html);
    }

    private async Task<ComponentResult> GetSqlCommandActionResult(SqlCommandAction sqlAction)
    {
        JJMessageBox? messageBox = null;

        var formStateData = await GetFormStateDataAsync();
        var parsedValues = ExpressionsService.ParseExpression(sqlAction.SqlCommand, formStateData);
        var sqlCommand = ExpressionDataAccessCommandFactory.Create(sqlAction.SqlCommand, parsedValues);

        try
        {
            await EntityRepository.SetCommandAsync(sqlCommand, FormElement.ConnectionId);
        }
        catch (Exception ex)
        {
            _logger.LogSqlActionException(ex, sqlCommand.Sql);
            var message = Localizer.GetExceptionMessage(ex);
            messageBox = ComponentFactory.MessageBox.Create(message, MessageIcon.Error);
        }

        //When the action is from the form toolbar
        if (sqlAction.Location is not null)
            DataPanel.Values = await EntityRepository.GetFieldsAsync(FormElement, CurrentActionMap!.PkFieldValues);

        if (messageBox is null)
        {
            CurrentActionMap = null;
            if (!string.IsNullOrEmpty(sqlAction.RedirectUrl))
            {
                return new RedirectComponentResult(sqlAction.RedirectUrl!);
            }
        }

        var result = await GetDefaultResult();

        if (result is HtmlComponentResult htmlComponentResult)
        {
            if (messageBox is not null)
                htmlComponentResult.HtmlBuilder.AppendComponent(messageBox);
        }

        return result;
    }

    private async Task<ComponentResult> GetPluginActionResult(PluginAction pluginAction)
    {
        var formStateData = await GetFormStateDataAsync(pluginAction is PluginFieldAction);

        PluginActionResult result;

        try
        {
            result = await GetPluginActionResult(pluginAction, formStateData, CurrentActionMap!.FieldName);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Error while executing Plugin Action.");
            result = PluginActionResult.Error(Localizer["Error"], exception.Message);
        }

        CurrentActionMap = null;

        var formResult = await GetDefaultResult(formStateData.Values);

        if (formResult is HtmlComponentResult htmlComponentResult)
        {
            htmlComponentResult.HtmlBuilder.AppendScriptIf(!string.IsNullOrEmpty(result.JsCallback),
                result.JsCallback!);
        }

        return formResult;
    }

    private async Task<PluginActionResult> GetPluginActionResult(PluginAction pluginAction,
        FormStateData formStateData, string? fieldName)
    {
        var pluginHandler = _pluginHandlers.First(p => p.Id == pluginAction.PluginId);

        switch (pluginHandler)
        {
            case IPluginActionHandler pluginActionHandler:
            {
                var context = new PluginActionContext
                {
                    ActionContext = GetActionContext(pluginAction, formStateData),
                    ConfigurationMap = pluginAction.ConfigurationMap
                };

                var result = await pluginActionHandler.ExecuteActionAsync(context);

                if (context.SecretValues.Count > 0)
                    SetSecretValues(context.SecretValues);

                return result;
            }
            case IPluginFieldActionHandler pluginFieldActionHandler:
            {
                var context = new PluginFieldActionContext
                {
                    ActionContext = GetActionContext(pluginAction,
                        formStateData, fieldName),
                    FieldMap = ((PluginFieldAction)pluginAction).FieldMap,
                    ConfigurationMap = pluginAction.ConfigurationMap
                };

                var result = await pluginFieldActionHandler.ExecuteActionAsync(context);

                if (context.SecretValues.Count > 0)
                    SetSecretValues(context.SecretValues);

                return result;
            }
            default:
                throw new JJMasterDataException("Invalid plugin handler");
        }
    }

    private void SetSecretValues(Dictionary<string, object?> secretValues)
    {
        DataPanel.SecretValues ??= new();
        DataHelper.CopyIntoDictionary(DataPanel.SecretValues, secretValues, true);
    }

    private Task<ComponentResult> GetGridViewResult()
    {
        if (CurrentAction is GridEditAction)
            SetEditMode();
        
        return GridView.GetResultAsync();
    }

    private void SetEditMode()
    {
        GridView.EnableEditMode = true;
        GridView.EnableSorting = false;
        GridView.EnableFilter = false;
        GridView.ShowPaging = false;
        GridView.ToolbarActions.InsertAction.SetVisible(false);
        GridView.ToolbarActions.RefreshAction.SetVisible(false);
        GridView.ToolbarActions.ImportAction.SetVisible(false);
        GridView.ToolbarActions.ExportAction.SetVisible(false);
        GridView.ToolbarActions.ConfigAction.SetVisible(false);
        GridView.ToolbarActions.GridEditAction.SetVisible(false);
        GridView.ToolbarActions.GridSaveAction.SetVisible(true);
        GridView.ToolbarActions.GridCancelAction.SetVisible(true);
    }

    private bool ContainsHiddenPkValues()
    {
        return !string.IsNullOrEmpty(CurrentContext.HttpContext!.Request.GetFormValue($"data-panel-pk-values-{FormElement.Name}"));
    }

    private async Task<ComponentResult> GetUpdateResult()
    {
        bool autoReloadFields;
        Dictionary<string, object?>? values;
        if (PageState is PageState.Update && ContainsHiddenPkValues())
        {
            autoReloadFields = true;
            values = await GetFormValuesAsync();
        }
        else
        {
            autoReloadFields = false;

            var filters = await GetFiltersWithDefaultValues(PageState.Update);

            var letter = await _formService.GetAsync(FormElement, filters!);
            values = letter.Result!;
            var errors = letter.Errors;
            if (errors.Count > 0)
            {
                return await GetGridResultWithErrors(errors);
            }
        }

        PageState = PageState.Update;
        return await GetFormResult(values, PageState, autoReloadFields);
    }

    private async Task<RenderedComponentResult> GetGridResultWithErrors(Dictionary<string, string> errors)
    {
        var messageFactory = ComponentFactory.MessageBox;
        var html = new HtmlBuilder(HtmlTag.Div);
        html.AppendComponent(messageFactory.Create(errors, MessageIcon.Warning));
        html.Append(await GridView.GetHtmlBuilderAsync());
        PageState = PageState.List;
        return new RenderedComponentResult(html);
    }

    private async Task<Dictionary<string, object>> GetFiltersWithDefaultValues(PageState pageState)
    {
        var fieldValuesService = GridView.FieldValuesService;

        var formStateData = new FormStateData(CurrentActionMap!.PkFieldValues!, UserValues, pageState);

        var filters = new Dictionary<string, object?>(formStateData.Values);

        var defaultValues = await fieldValuesService.GetDefaultValuesAsync(
            FormElement,
            formStateData,
            allowSqlValues: false);

        DataHelper.CopyIntoDictionary(filters, defaultValues, true);

        DataHelper.RemoveNullValues(filters);

        return filters!;
    }

    private async Task<ComponentResult> GetDefaultResult(Dictionary<string, object?>? formValues = null)
    {
        var containsGridAction = false;
        if (GridView.TableActions.Any(a => a is InsertSelectionAction))
        {
            containsGridAction = !string.IsNullOrEmpty(CurrentContext.HttpContext!.Request.GetFormValue($"grid-view-action-map-{Name}"));
        }
        
        if (PageState is PageState.List || containsGridAction)
            return await GetGridViewResult();

        switch (PageState)
        {
            case PageState.Insert:
            {
                return await GetInsertResult(formValues: formValues);
            }
            case PageState.Update or PageState.View:
            {
                formValues ??= await GetFormValuesAsync();
                var reloadFields = IsReloadFields();
                return await GetFormResult(formValues, PageState, reloadFields);
            }
            default:
                return await GetGridViewResult();
        }
    }

    private bool IsReloadFields()
    {
        return CurrentContext.HttpContext!.Request.HasFormContentType &&
               DataPanel.PageState is not PageState.View &&
               CurrentAction is not PluginAction;
    }

    private async Task<ComponentResult> GetInsertResult(Dictionary<string, object?>? formValues = null)
    {
        var insertAction = GridView.ToolbarActions.InsertAction;
        var formData = new FormStateData(RelationValues!, UserValues, PageState.List);
        var isInsertSelection = !string.IsNullOrEmpty(insertAction.ElementNameToSelect);

        var isVisible = ExpressionsService.GetBoolValue(insertAction.VisibleExpression, formData);

        if (!isVisible)
            throw new UnauthorizedAccessException(Localizer["Insert action is not enabled"]);

        if (isInsertSelection)
        {
            var insertSelectionFormView = await GetInsertSelectionFormView();
            if (insertSelectionFormView.GridView.HasAction() || PageState is PageState.Insert)
            {
                return await GetInsertSelectionListResult();
            }
        }

        formValues ??= await GetFormValuesAsync();

        var reloadFields = DataPanel.PageState is not PageState.View && CurrentAction is not PluginAction;

        if (PageState == PageState.Insert)
        {
            DataHelper.CopyIntoDictionary(formValues, RelationValues!);

            return await GetFormResult(formValues, PageState.Insert, reloadFields);
        }

        PageState = PageState.Insert;

        if (isInsertSelection)
            return await GetInsertSelectionListResult();

        return await GetFormResult(formValues, PageState.Insert, reloadFields);
    }

    private async Task<ComponentResult> GetInsertSelectionListResult()
    {
        var formView = await GetInsertSelectionFormView();
        var html = new HtmlBuilder(HtmlTag.Div);
        html.AppendHiddenInput($"form-view-insert-selection-values-{Name}");

        var result = await formView.GetFormResultAsync();

        CurrentActionMap = null;

        if (result is HtmlComponentResult htmlComponentResult)
        {
            html.Append(htmlComponentResult.HtmlBuilder);
        }
        else
        {
            return result;
        }

        return new RenderedComponentResult(html);
    }

    private async ValueTask<JJFormView> GetInsertSelectionFormView()
    {
        if (_insertSelectionFormView != null)
            return _insertSelectionFormView;

        var elementNameToSelect = GridView.InsertAction.ElementNameToSelect ?? throw new JJMasterDataException("Element name to select cannot be null.");
        
        _insertSelectionFormView = await ComponentFactory.FormView.CreateAsync(elementNameToSelect);
        _insertSelectionFormView.FormElement.ParentName = FormElement.Name;
        _insertSelectionFormView.UserValues = UserValues;
        _insertSelectionFormView.GridView.OnRenderAction += InsertSelectionOnRenderAction;
        _insertSelectionFormView.GridView.ToolbarActions.Add(GetInsertSelectionBackAction());
        _insertSelectionFormView.GridView.TableActions.Add(new InsertSelectionAction());

        return _insertSelectionFormView;
    }

    private ScriptAction GetInsertSelectionBackAction()
    {
        return new ScriptAction
        {
            Name = "back-action",
            Icon = FontAwesomeIcon.ArrowLeft,
            Text = Localizer["Back"],
            ShowAsButton = true,
            OnClientClick = Scripts.GetSetPageStateScript(PageState.List),
            IsDefaultOption = true
        };
    }

    private async Task<ComponentResult> GetInsertSelectionResult()
    {
        var insertValues = DataProtectionService.ProtectDictionary(FormValues[$"form-view-insert-selection-values-{Name}"]!);
        var html = new HtmlBuilder(HtmlTag.Div);

        var childElementName = GridView.ToolbarActions.InsertAction.ElementNameToSelect ?? throw new JJMasterDataException("Element name to select cannot be null.");
        var childElement = await _dataDictionaryService.GetFormElementAsync(childElementName);

        var selectionValues = await EntityRepository.GetFieldsAsync(childElement, insertValues);

        var mappedFkValues = DataHelper.GetRelationValues(FormElement, selectionValues, true);

        var values =
            await _fieldValuesService.MergeWithExpressionValuesAsync(FormElement,
                new FormStateData(mappedFkValues!, UserValues, PageState.Insert));

        var errors = await InsertFormValuesAsync(values, false);

        if (errors.Count > 0)
        {
            html.AppendComponent(ComponentFactory.MessageBox.Create(errors, MessageIcon.Warning));
            var insertSelectionResult = await GetInsertSelectionListResult();

            if (insertSelectionResult is RenderedComponentResult renderedComponentResult)
            {
                html.Append((HtmlBuilder?)renderedComponentResult.HtmlBuilder);
            }
            else
            {
                return insertSelectionResult;
            }

            PageState = PageState.Insert;
        }
        else
        {
            var pks = DataHelper.GetPkValues(FormElement, values);

            var dbValues = await EntityRepository.GetFieldsAsync(FormElement, pks);

            DataHelper.CopyIntoDictionary(values, dbValues);

            PageState = PageState.Update;

            var result = await GetFormResult(values, PageState, false);

            if (result is RenderedComponentResult renderedComponentResult)
            {
                html.Append((HtmlBuilder?)renderedComponentResult.HtmlBuilder);
            }
            else
            {
                return result;
            }
        }

        AppendFormViewHiddenInputs(html);

        html.WithId(Name);

        return new ContentComponentResult(html);
    }

    private async Task<ComponentResult> GetViewResult()
    {
        if (CurrentActionMap == null)
        {
            PageState = PageState.List;
            return await GetGridViewResult();
        }

        PageState = PageState.View;
        var filters = await GetFiltersWithDefaultValues(PageState.View);

        var letter = await _formService.GetAsync(FormElement, filters!);
        var values = letter.Result!;
        var errors = letter.Errors;
        if (errors.Count > 0)
        {
            return await GetGridResultWithErrors(errors);
        }

        return await GetFormResult(values!, PageState, false);
    }

    private async Task<ComponentResult> GetDeleteResult()
    {
        var html = new HtmlBuilder(HtmlTag.Div);
        var messageFactory = ComponentFactory.MessageBox;

        var filters = await GetFiltersWithDefaultValues(PageState.Delete);

        var errors = await DeleteFormValuesAsync(filters!);
        if (errors.Count > 0)
        {
            html.AppendComponent(messageFactory.Create(errors, MessageIcon.Warning));
        }
        else
        {
            if (GridView.EnableMultiSelect)
                GridView.ClearSelectedGridValues();
        }

        if (!string.IsNullOrEmpty(UrlRedirect))
        {
            return new RedirectComponentResult(UrlRedirect!);
        }

        html.Append(await GridView.GetHtmlBuilderAsync());
        PageState = PageState.List;

        return new RenderedComponentResult(html);
    }

    private async Task<ComponentResult> GetAuditLogResult()
    {
        var actionMap = _currentActionMap;
        var script = new StringBuilder();
        script.Append($"setPageState('{Name}',{(int)PageState.List});");
        script.Append($"document.getElementById('current-action-map-{Name}').value = null; ");
        script.AppendLine("getMasterDataForm().submit(); ");

        var goBackAction = new ScriptAction
        {
            Name = "go-back-action",
            Icon = FontAwesomeIcon.Backward,
            ShowAsButton = true,
            Text = Localizer["Back"],
            OnClientClick = script.ToString()
        };

        if (PageState == PageState.View)
        {
            var html = new HtmlBuilder(HtmlTag.Div);

            var logDetailsHtml = await AuditLogView.GetLogDetailsHtmlAsync(actionMap?.PkFieldValues!);

            html.Append(logDetailsHtml);

            if (actionMap?.PkFieldValues != null)
                html.AppendComponent(await GetAuditLogBottomBar());

            return new ContentComponentResult(html);
        }

        AuditLogView.GridView.AddToolbarAction(goBackAction);

        return await AuditLogView.GetResultAsync();
    }

    private async Task<ComponentResult> GetImportationResult()
    {
        var action = GridView.ImportAction;
        var formStateData = await GridView.GetFormStateDataAsync();
        bool isVisible = ExpressionsService.GetBoolValue(action.VisibleExpression, formStateData);
        if (!isVisible)
            throw new UnauthorizedAccessException(Localizer["Import action not enabled"]);

        var html = new HtmlBuilder(HtmlTag.Div);

        if (ShowTitle)
            html.AppendComponent(GetTitle(new FormStateData(UserValues, PageState.Import)));

        PageState = PageState.Import;

        DataImportation.UserValues = UserValues;
        DataImportation.ProcessOptions = action.ProcessOptions;
        DataImportation.EnableAuditLog = ExpressionsService.GetBoolValue(
            GridView.ToolbarActions.AuditLogGridToolbarAction.VisibleExpression, formStateData);

        var result = await DataImportation.GetResultAsync();

        if (result is RenderedComponentResult renderedComponentResult)
        {
            html.Append((HtmlBuilder?)renderedComponentResult.HtmlBuilder);
        }
        else
        {
            return result;
        }
        
        return new RenderedComponentResult(html);
    }

    private Task<ComponentResult> GetFormResult(Dictionary<string, object?> values, PageState pageState,
        bool autoReloadFormFields)
    {
        return GetFormResult(values, new(), pageState, autoReloadFormFields);
    }

    private async Task<ComponentResult> GetFormResult(Dictionary<string, object?> values,
        Dictionary<string, string> errors,
        PageState pageState, bool autoReloadFormFields)
    {
        var visibleRelationships = GetVisibleRelationships(values, pageState);
        var containsRelationshipLayout = ContainsRelationshipLayout(visibleRelationships);

        if (!containsRelationshipLayout && !DataPanel.HasCustomPanelState &&
            RelationshipType is not RelationshipType.OneToOne)
        {
            DataPanel.PageState = pageState;
        }

        DataPanel.Errors = errors;
        DataPanel.Values = values;
        DataPanel.AutoReloadFormFields = autoReloadFormFields;
        DataPanel.IsAtModal = _internalAction?.ElementRedirect.ShowAsModal == true ||
                              CurrentAction is IModalAction { ShowAsModal: true };

        if (!containsRelationshipLayout)
            return await GetDataPanelResult();

        var relationshipResult = await GetRelationshipLayoutResult(visibleRelationships, values);

        if (relationshipResult is not HtmlComponentResult htmlComponentResult)
            return relationshipResult;

        var parentIsHidden = !visibleRelationships.Any(r => r.IsParent);

        if (parentIsHidden)
            DataPanel.AppendHiddenInputs(htmlComponentResult.HtmlBuilder);

        return relationshipResult;
    }

    internal async Task<ComponentResult> GetRelationshipLayoutResult(
        List<FormElementRelationship> visibleRelationships,
        Dictionary<string, object?> values)
    {
        var formStateData = new FormStateData(values, UserValues, PageState);
        var html = new HtmlBuilder(HtmlTag.Div);
        if (ShowTitle)
            html.AppendComponent(GetTitle(formStateData));

        var layout = new FormViewRelationshipLayout(this, visibleRelationships, formStateData);

        var relationshipsResult = await layout.GetRelationshipsResult();

        if (relationshipsResult is HtmlComponentResult htmlResult)
        {
            var topActions = GetTopToolbarActions(FormElement);

            html.PrependComponent(await GetFormToolbarAsync(topActions));

            if (IsChildFormView)
                html.Append(htmlResult.HtmlBuilder);
            else
                html.AppendComponent(new JJCard
                {
                    Content = htmlResult.HtmlBuilder
                });
            var toolbarActions = FormElement.Options.FormToolbarActions;

            var bottomActions =
                toolbarActions.FindAll(a => a.Location is FormToolbarActionLocation.Bottom);

            if (!IsChildFormView)
                toolbarActions.BackAction.SetVisible(true);

            html.AppendComponent(await GetFormToolbarAsync(bottomActions));

            return new RenderedComponentResult(html);
        }

        return relationshipsResult;
    }

    private void ConfigureFormToolbar()
    {
        var formToolbarActions = FormElement.Options.FormToolbarActions;
        var panelState = DataPanel.PageState;

        if (panelState is PageState.View)
        {
            formToolbarActions.CancelAction.SetVisible(false);
            formToolbarActions.SaveAction.SetVisible(false);
        }

        switch (PageState)
        {
            case PageState.Insert when panelState is PageState.Insert:
                formToolbarActions.BackAction.SetVisible(false);
                if (RelationshipType is RelationshipType.OneToOne)
                    formToolbarActions.CancelAction.SetVisible(false);
                break;
            case PageState.Insert when IsInsertAtGridView:
                formToolbarActions.CancelAction.SetVisible(false);
                break;
            case PageState.Update when panelState is PageState.View:
                formToolbarActions.FormEditAction.SetVisible(true);
                formToolbarActions.SaveAction.SetVisible(false);
                formToolbarActions.CancelAction.SetVisible(false);
                break;
            case PageState.Update:
                formToolbarActions.FormEditAction.SetVisible(false);
                formToolbarActions.BackAction.SetVisible(false);
                break;
            case PageState.View when RelationshipType is RelationshipType.OneToOne:
            {
                formToolbarActions.BackAction.SetVisible(false);
                break;
            }
        }
    }

    private async Task<ComponentResult> GetDataPanelResult()
    {
        var panelHtml = await GetDataPanelHtml();
        panelHtml.AppendScript($"setPageState('{Name}',{(int)PageState})");
        
        if (ShowTitle && !IsInsertAtGridView)
            panelHtml.PrependComponent(GetTitle(new FormStateData(DataPanel.Values, UserValues, PageState)));

        return new RenderedComponentResult(panelHtml);
    }

    private List<FormElementRelationship> GetVisibleRelationships(
        Dictionary<string, object?> values,
        PageState pageState)
    {
        var formStateData = new FormStateData(values, pageState);
        var visibleRelationships = FormElement
            .Relationships
            .FindAll(r => (r.ViewType != RelationshipViewType.None || r.IsParent) &&
                          ExpressionsService.GetBoolValue(r.Panel.VisibleExpression, formStateData));
        return visibleRelationships;
    }

    internal bool ContainsRelationshipLayout(FormStateData formStateData)
    {
        var visibleRelationships = GetVisibleRelationships(formStateData.Values, formStateData.PageState);
        return ContainsRelationshipLayout(visibleRelationships);
    }

    private static bool ContainsRelationshipLayout(List<FormElementRelationship> visibleRelationships)
    {
        return visibleRelationships.Count > 0 && visibleRelationships.Any(r => !r.IsParent);
    }

    private async Task<HtmlBuilder> GetDataPanelHtml()
    {
        var formHtml = new HtmlBuilder(HtmlTag.Div);

        ConfigureFormToolbar();

        var topToolbarActions = GetTopToolbarActions(FormElement);

        formHtml.AppendComponent(await GetFormToolbarAsync(topToolbarActions));

        if (!IsInsertAtGridView || (IsInsertAtGridView && DataPanel.Errors.Count != 0))
            DataPanel.Values = await DataPanel.GetFormValuesAsync();

        var parentPanelHtml = await DataPanel.GetHtmlBuilderAsync();

        var panelAndBottomToolbarActions = GetPanelToolbarActions(FormElement);
        panelAndBottomToolbarActions.AddRange(GetBottomToolbarActions(FormElement));

        var toolbar = await GetFormToolbarAsync(panelAndBottomToolbarActions);

        formHtml.Append(parentPanelHtml);

        formHtml.AppendComponent(toolbar);

        if (DataPanel.Errors.Count > 0)
            formHtml.AppendComponent(GetValidationSummary());

        return formHtml;
    }

    internal async Task<HtmlBuilder> GetParentPanelHtmlAtRelationship(FormElementRelationship relationship)
    {
        var formHtml = new HtmlBuilder(HtmlTag.Div);

        DataPanel.Values = await DataPanel.GetFormValuesAsync();

        if (!DataPanel.ContainsPanelState())
            DataPanel.PageState = relationship.EditModeOpenByDefault ? PageState : PageState.View;
        else if (ComponentContext is ComponentContext.RenderComponent)
            DataPanel.PageState = relationship.EditModeOpenByDefault ? DataPanel.PageState : PageState.View;

        // The relationship layout is already rendered inside a card.
        DataPanel.RenderPanelGroup = false;
        
        var parentPanelHtml = await DataPanel.GetHtmlBuilderAsync();

        ConfigureFormToolbar();

        var panelToolbarActions = GetPanelToolbarActions(FormElement);

        var toolbar = await GetFormToolbarAsync(panelToolbarActions);

        formHtml.Append(parentPanelHtml);

        formHtml.AppendComponent(toolbar);

        if (DataPanel.Errors.Count > 0)
            formHtml.AppendComponent(GetValidationSummary());

        return formHtml;
    }

    private static List<BasicAction> GetPanelToolbarActions(FormElement formElement)
    {
        var toolbarActions = formElement.Options.FormToolbarActions
            .FindAll(a => a.Location == FormToolbarActionLocation.Panel);

        return toolbarActions;
    }

    private static List<BasicAction> GetTopToolbarActions(FormElement formElement)
    {
        var toolbarActions = formElement.Options.FormToolbarActions
            .FindAll(a => a.Location == FormToolbarActionLocation.Top);

        return toolbarActions;
    }

    private static List<BasicAction> GetBottomToolbarActions(FormElement formElement)
    {
        var toolbarActions = formElement.Options.FormToolbarActions
            .FindAll(a => a.Location == FormToolbarActionLocation.Bottom);

        return toolbarActions;
    }

    private async ValueTask<JJToolbar> GetAuditLogBottomBar()
    {
        var formStateData = await GetFormStateDataAsync();
        var hideAuditLogButton =
            ComponentFactory.ActionButton.CreateFormToolbarButton(
                FormElement.Options.FormToolbarActions.BackAction, formStateData, this);

        var toolbar = new JJToolbar
        {
            CssClass = "pb-3 mt-3"
        };
        toolbar.Items.Add(hideAuditLogButton.GetHtmlBuilder());
        return toolbar;
    }

    private async ValueTask<JJToolbar> GetFormToolbarAsync(List<BasicAction> actions)
    {
        var toolbar = new JJToolbar
        {
            CssClass = "mb-3"
        };
        
        var formStateData = await GetFormStateDataAsync();

        List<JJLinkButton> groupedActions = [];
        var actionButtonFactory = ComponentFactory.ActionButton;
        
        foreach (var action in actions.OrderBy(a=>a.Order))
        {
            var linkButton = actionButtonFactory.CreateFormToolbarButton(action, formStateData, this);

            if (!action.IsGroup)
            {
                if (action is SaveAction saveAction)
                {
                    saveAction.EnterKeyBehavior = DataPanel.FormUI.EnterKey;
                }

                toolbar.Items.Add(linkButton.GetHtmlBuilder());
            }
            else
            {
                groupedActions.Add(linkButton);
            }
        }

        if (groupedActions.Count > 0)
        {
            var btnGroup = new JJLinkButtonGroup
            {
                CaretHtml = new HtmlBuilder(Localizer["More"], encode:false),
                Actions = groupedActions,
                ShowAsButton = true
            };

            btnGroup.CssClass = BootstrapHelper.PullRight;
            toolbar.Items.Add(btnGroup.GetHtmlBuilder());
        }

        return toolbar;
    }

    private void InsertSelectionOnRenderAction(object? sender, ActionEventArgs args)
    {
        if (sender is not JJGridView gridView)
            return;

        if (args.ActionName is not InsertSelectionAction.ActionName)
            return;

        args.LinkButton.Tooltip = Localizer["Select"];
        
        var pkValues = DataHelper.GetPkValues(gridView.FormElement, args.FieldValues);
        
        args.LinkButton.OnClientClick = Scripts.GetInsertSelectionScript(pkValues!);

    }

    /// <summary>
    /// Insert or updates the records in the database.
    /// </summary>
    /// <returns>The list of errors.</returns>
    public async Task<Dictionary<string, string>> InsertOrReplaceFormValuesAsync(Dictionary<string, object?> values)
    {
        var dataContext = new DataContext(CurrentContext.HttpContext!.Request, DataContextSource.Form, UserId);
        var result = await _formService.InsertOrReplaceAsync(FormElement, values, dataContext);
        if (result.Errors.Count == 0)
        {
            await _uploadViewManager.PromoteDraftFilesAsync(FormElement, DataPanel.Values);
        }
        
        UrlRedirect = result.UrlRedirect;
        return result.Errors;
    }
    
    /// <summary>
    /// Insert the records in the database.
    /// </summary>
    /// <returns>The list of errors.</returns>
    public async Task<Dictionary<string, string>> InsertFormValuesAsync(
        Dictionary<string, object?> values,
        bool validateFields = true)
    {
        var dataContext = new DataContext(CurrentContext.HttpContext!.Request, DataContextSource.Form, UserId);
        var result = await _formService.InsertAsync(FormElement, values, dataContext, validateFields);
        if (result.Errors.Count == 0)
        {
            await _uploadViewManager.PromoteDraftFilesAsync(FormElement, DataPanel.Values);
        }
        
        UrlRedirect = result.UrlRedirect;
        return result.Errors;
    }

    /// <summary>
    /// Update the records in the database.
    /// </summary>
    /// <returns>The list of errors.</returns>
    public async Task<Dictionary<string, string>> UpdateFormValuesAsync(Dictionary<string, object?> values)
    {
        var dataContext = new DataContext(CurrentContext.HttpContext!.Request, DataContextSource.Form, UserId);
        var result = await _formService.UpdateAsync(FormElement, values, dataContext);
        if (result.Errors.Count == 0)
        {
            await _uploadViewManager.PromoteDraftFilesAsync(FormElement, DataPanel.Values);
        }
        
        UrlRedirect = result.UrlRedirect;
        return result.Errors;
    }

    public async Task<Dictionary<string, string>> DeleteFormValuesAsync(Dictionary<string, object?>? filter)
    {
        var dataContext = new DataContext(CurrentContext.HttpContext!.Request, DataContextSource.Form, UserId);
        var formStateData = new FormStateData(filter!, UserValues, PageState.Delete);
        var values = await _fieldValuesService.MergeWithExpressionValuesAsync(FormElement, formStateData);
        var result = await _formService.DeleteAsync(FormElement, values!, dataContext);
        if (result.Errors.Count == 0)
        {
            await _uploadViewManager.ClearTemporaryFilesAsync(FormElement);
        }
        UrlRedirect = result.UrlRedirect;
        return result.Errors;
    }
    
    public async Task<Dictionary<string, object?>> GetFormValuesAsync()
    {
        var values = await DataPanel.GetFormValuesAsync();

        if (RelationValues.Count == 0)
            return values;

        DataHelper.CopyIntoDictionary(values, RelationValues!);

        return values;
    }
    
    public Dictionary<string, string> ValidateFields(Dictionary<string, object?> values, PageState pageState)
    {
        DataPanel.Values = values;
        var errors = DataPanel.ValidateFields(values, pageState);
        return errors;
    }
    
    public async ValueTask<Dictionary<string, string>> ValidateFieldsAsync(Dictionary<string, object?> values)
    {
        DataPanel.Values = values;
        var errors = await DataPanel.ValidateFieldsAsync(values);
        return errors;
    }

    public async ValueTask<FormStateData> GetFormStateDataAsync()
    {
        if (_formStateData != null)
            return _formStateData;

        var initialValues = new Dictionary<string, object?>();

        if (_dataPanel is not null)
            DataHelper.CopyIntoDictionary(initialValues, DataPanel.Values);

        if (_currentActionMap is not null)
            DataHelper.CopyIntoDictionary(initialValues, CurrentActionMap!.PkFieldValues!);
        
        if (RelationValues?.Count > 0)
            DataHelper.CopyIntoDictionary(initialValues, RelationValues!);
        
        var initialFormStateData = new FormStateData(initialValues, UserValues, PageState);
        var reloadFormFields = IsReloadFields();
        var values =
            await _formValuesService.GetFormValuesWithMergedValuesAsync(FormElement, initialFormStateData,
                reloadFormFields, IsInternalActionFormView ? DataPanel.FieldNamePrefix : null);

        _formStateData = new FormStateData(values, UserValues, PageState);
        return _formStateData;
    }

    internal async ValueTask RefreshFormStateData()
    {
        var formState = new FormStateData(new Dictionary<string, object?>(), UserValues, PageState);
        var values = await _formValuesService.GetFormValuesWithMergedValuesAsync(FormElement, formState, false);
        _formStateData = new FormStateData(values, UserValues, PageState);
    }

    public async ValueTask<FormStateData> GetFormStateDataAsync(bool reloadFormFields)
    {
        var initialValues = new Dictionary<string, object?>();

        if (_dataPanel is not null)
            DataHelper.CopyIntoDictionary(initialValues, DataPanel.Values);

        if (_currentActionMap is not null)
            DataHelper.CopyIntoDictionary(initialValues, CurrentActionMap!.PkFieldValues!);

        var initialFormStateData = new FormStateData(initialValues, UserValues, PageState);
        var values =
            await _formValuesService.GetFormValuesWithMergedValuesAsync(FormElement, initialFormStateData,
                reloadFormFields, IsInternalActionFormView ? DataPanel.FieldNamePrefix : null);

        var formStateData = new FormStateData(values, UserValues, PageState);
        return formStateData;
    }

    public Dictionary<string, object> GetRelationValuesFromForm()
    {
        var encryptedRelationValues = CurrentContext.HttpContext!.Request.GetFormValue($"form-view-relation-values-{FormElement.Name}");

        if (string.IsNullOrEmpty(encryptedRelationValues))
            return new Dictionary<string, object>();

        return DataProtectionService.ProtectDictionary(encryptedRelationValues);
    }

    public JJValidationSummary GetValidationSummary()
    {
        var validationSummary = new JJValidationSummary
        {
            Title = Localizer["Invalid data"]
        };

        foreach (var error in DataPanel.Errors)
        {
            if (FormElement.Fields.TryGetField(error.Key, out var field))
            {
                validationSummary.HtmlErrors.Add(GetFieldLinkHtml(field, error.Value));
            }
            else
            {
                validationSummary.Errors.Add(error.Value);
            }
        }

        return validationSummary;
    }
    
    private HtmlBuilder GetFieldLinkHtml(FormElementField field, string error)
    {
        var link = new HtmlBuilder(HtmlTag.A);
        link.WithAttribute("href", "javascript:void(0)");
        link.WithOnClick($"javascript:$('#{DataPanel.FieldNamePrefix}{field.Name}').focus();");
        link.WithCssClass("alert-link fw-normal");
        
        link.AppendText(error);

        return link;
    }

    internal void DisableActionsAtViewMode()
    {
        foreach (var action in FormElement.Options.GridTableActions)
        {
            if (action is not ViewAction)
            {
                action.SetVisible(false);
            }
        }

        foreach (var action in FormElement.Options.GridToolbarActions)
        {
            if (action 
                is not FilterAction 
                and not RefreshAction 
                and not LegendAction 
                and not ExportAction 
                and not ConfigAction)
            {
                action.SetVisible(false);
            }
        }
    }

    public ActionContext GetActionContext(BasicAction action, FormStateData formStateData, string? fieldName = null)
    {
        return new ActionContext
        {
            Action = action,
            FormElement = FormElement,
            FormStateData = formStateData,
            FieldName = fieldName,
            ParentComponentName = Name
        };
    }

    public void AddFormEventHandler(IFormEventHandler? formEventHandler)
    {
        if (formEventHandler == null)
            return;
        OnBeforeInsertAsync += formEventHandler.OnBeforeInsertAsync;
        OnBeforeDeleteAsync += formEventHandler.OnBeforeDeleteAsync;
        OnBeforeUpdateAsync += formEventHandler.OnBeforeUpdateAsync;
        OnBeforeImportAsync += formEventHandler.OnBeforeImportAsync;
        OnAfterDeleteAsync += formEventHandler.OnAfterDeleteAsync;
        OnAfterInsertAsync += formEventHandler.OnAfterInsertAsync;
        OnAfterUpdateAsync += formEventHandler.OnAfterUpdateAsync;
    }

    private JJTitle GetTitle(FormStateData formStateData)
    {
        return ComponentFactory.Title.Create(FormElement, formStateData, TitleActions);
    }

    public void SetUserValues(string key, string value)
    {
        UserValues[key] = value;
    }
    
    public static implicit operator JJGridView(JJFormView formView) => formView.GridView;
    public static implicit operator JJDataPanel(JJFormView formView) => formView.DataPanel;
}
