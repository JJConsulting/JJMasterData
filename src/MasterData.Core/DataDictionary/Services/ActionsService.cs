#nullable disable warnings
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using JetBrains.Annotations;
using JJMasterData.Core.DataDictionary.Models;
using JJMasterData.Core.DataDictionary.Models.Actions;
using JJMasterData.Core.DataManager.Expressions.Abstractions;
using Microsoft.Extensions.Localization;

namespace JJMasterData.Core.DataDictionary.Services;

public class ActionsService(IValidationDictionary validationDictionary,
        IStringLocalizer<MasterDataResources> stringLocalizer,
        DataDictionaryService dataDictionaryService,
        IEnumerable<IExpressionProvider> expressionProviders,
        IEnumerable<IPluginHandler> pluginHandlers)
    : DataDictionaryServiceBase(validationDictionary, dataDictionaryService,stringLocalizer)
{
    public async Task<bool> DeleteActionAsync(string elementName, string actionName, ActionSource context, string? fieldName = null)
    {
        var dicParser = await DataDictionaryService.GetFormElementAsync(elementName);
        DeleteAction(dicParser, actionName, context, fieldName);
        await DataDictionaryService.InsertOrReplaceAsync(dicParser);

        return true;
    }

    private static void DeleteAction(FormElement formElement, string originalName, ActionSource context, string? fieldName = null)
    {
        if (originalName == null)
            return;

        switch (context)
        {
            case ActionSource.Field:
            {
                var field = formElement.Fields[fieldName];
                var fieldAction = field.Actions[originalName];
                field.Actions.Remove(fieldAction);
                break;
            }
            case ActionSource.GridTable:
            {
                var gridTableAction = formElement.Options.GridTableActions[originalName];
                formElement.Options.GridTableActions.Remove(gridTableAction);
                break;
            }
            case ActionSource.GridToolbar:
            {
                var gridToolbarAction = formElement.Options.GridToolbarActions[originalName];
                formElement.Options.GridToolbarActions.Remove(gridToolbarAction);
                break;
            }
            case ActionSource.FormToolbar:
                var formToolbarAction = formElement.Options.FormToolbarActions[originalName];
                formElement.Options.FormToolbarActions.Remove(formToolbarAction);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(context), context, null);
        }
    }

    public async Task<bool> SaveAction(string elementName, BasicAction action, ActionSource context, string? originalName, string? fieldName = null)
    {
        var formElement = await DataDictionaryService.GetFormElementAsync(elementName);
        ValidateActionName(formElement, action.Name, originalName, context, fieldName);
        ValidateAction(formElement, action, fieldName);

        if (!IsValid)
            return false;

        if (originalName != null && !originalName.Equals(action.Name))
        {
            DeleteAction(formElement, originalName, context, fieldName);
        }
                
        switch (context)
        {
            case ActionSource.Field:
            {
                var field = formElement.Fields[fieldName];
                field.Actions.Set(action);

                if (action.IsDefaultOption)
                    field.Actions.SetDefaultOption(action.Name);
                break;
            }
            case ActionSource.GridTable:
            {
                formElement.Options.GridTableActions.Set(action);

                if (action.IsDefaultOption)
                    formElement.Options.GridTableActions.SetDefaultOption(action.Name);
                break;
            }
            case ActionSource.GridToolbar:
                formElement.Options.GridToolbarActions.Set(action);
                break;
            case ActionSource.FormToolbar:
                formElement.Options.FormToolbarActions.Set(action);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(context), context, null);
        }

        await DataDictionaryService.InsertOrReplaceAsync(formElement);

        return true;
    }

    private void ValidateActionName(FormElement formElement, string actionName, string originalName, ActionSource context, string? fieldName = null)
    {
        if (string.IsNullOrWhiteSpace(actionName))
        {
            AddError(nameof(actionName), StringLocalizer["Required [Name] field"]);
        }

        if (originalName?.Equals(actionName) == true)
            return;
        
        IEnumerable<BasicAction> actions = null;
        switch (context)
        {
            case ActionSource.Field:
            {
                var field = formElement.Fields[fieldName];
                actions = field.Actions.GetAllSorted();
                break;
            }
            case ActionSource.GridTable:
                actions = formElement.Options.GridTableActions.GetAllSorted();
                break;
            case ActionSource.GridToolbar:
                actions = formElement.Options.GridToolbarActions.GetAllSorted();
                break;
        }

        if (actions == null) 
            return;
        
        foreach (var a in actions)
        {
            if (a.Name.Equals(actionName))
                AddError(nameof(actionName),
                    StringLocalizer["Invalid [Name] field! There is already an action registered with that name."]);
        }
    }

    private void ValidateAction(FormElement formElement, BasicAction action, [CanBeNull] string? fieldName = null)
    {
        if (string.IsNullOrWhiteSpace(action.VisibleExpression))
            AddError(nameof(action.VisibleExpression), StringLocalizer["Required [VisibleExpression] field"]);
        else if (!ValidateExpression(action.VisibleExpression, expressionProviders.GetSyncProvidersPrefixes()))
            AddError(nameof(action.VisibleExpression), StringLocalizer["Invalid [VisibleExpression] field"]);

        if (string.IsNullOrWhiteSpace(action.EnableExpression))
            AddError(nameof(action.EnableExpression), "Required [EnableExpression] field");
        else if (!ValidateExpression(action.EnableExpression, expressionProviders.GetSyncProvidersPrefixes()))
            AddError(nameof(action.EnableExpression), "Invalid [EnableExpression] field");

        switch (action)
        {
            case SqlCommandAction sqlAction:
            {
                if (string.IsNullOrEmpty(sqlAction.SqlCommand))
                    AddError(nameof(sqlAction.SqlCommand), StringLocalizer["Required [Sql Command] field"]);

                if (!formElement.Options.Grid.EnableMultiSelect && sqlAction.ApplyOnSelected)
                    AddError(nameof(sqlAction.ApplyOnSelected), StringLocalizer["[Apply On Selected] field can only be enabled if the EnableMultiSelect option of the grid is enabled"]);
                break;
            }
            case UrlRedirectAction urlAction:
            {
                if (string.IsNullOrEmpty(urlAction.UrlRedirect))
                    AddError(nameof(urlAction.UrlRedirect), StringLocalizer["Required [Url Redirect] field"]);
                break;
            }
            case ScriptAction scriptAction:
            {
                if (string.IsNullOrEmpty(scriptAction.OnClientClick))
                    AddError(nameof(scriptAction.OnClientClick), StringLocalizer["Required [JavaScript Command] field"]);
                break;
            }
            case InternalAction internalAction:
            {
                if (string.IsNullOrEmpty(internalAction.ElementRedirect.ElementNameRedirect))
                    AddError(nameof(internalAction.ElementRedirect.ElementNameRedirect), StringLocalizer["Required [Entity Name] field"]);
                break;
            }
            case PluginAction pluginAction:
            {
                var pluginHandler = pluginHandlers.First(p => p.Id == pluginAction.PluginId);
                if (pluginAction is PluginFieldAction pluginFieldAction)
                {
                    if (!formElement.Fields[fieldName!].AutoPostBack && pluginFieldAction.TriggerOnChange)
                    {
                        AddError(nameof(PluginFieldAction.TriggerOnChange), StringLocalizer["To use [AutoTriggerOnChange], [AutoPostBack] must be enabled at your field"]);
                    }
                }

                if (pluginHandler.ConfigurationFields != null)
                {
                    foreach (var kvp in pluginAction.ConfigurationMap)
                    {
                        var pluginField = pluginHandler.ConfigurationFields.First(f => f.Name == kvp.Key);

                        if (pluginField.Required && string.IsNullOrEmpty(pluginAction.ConfigurationMap[kvp.Key]?.ToString()))
                        {
                            AddError(nameof(PluginFieldAction.ConfigurationMap), StringLocalizer[$"[{kvp.Key} is required]"]);
                        }
                    }
                }
                
                break;
            }
        }
    }

    public async Task<bool> SortActionsAsync(string elementName, string[] listAction, ActionSource actionContext, string? fieldName)
    {
        var formElement = await DataDictionaryService.GetFormElementAsync(elementName);
        for (int i = 0; i < listAction.Length; i++)
        {
            string actionName = listAction[i];

            var action = actionContext switch
            {
                ActionSource.GridTable => formElement.Options.GridTableActions[actionName],
                ActionSource.GridToolbar => formElement.Options.GridToolbarActions[actionName],
                ActionSource.Field => formElement.Fields[fieldName].Actions[actionName],
                ActionSource.FormToolbar => formElement.Options.FormToolbarActions[actionName],
                _ => throw new ArgumentOutOfRangeException(nameof(actionContext), actionContext, null)
            };
            action.Order = i + 1;
        }
        await DataDictionaryService.InsertOrReplaceAsync(formElement);

        return true;
    }

    public async Task<bool> EnableDisable(string elementName, string actionName, ActionSource actionContext, bool visibility, string? fieldName = null)
    {
        var dicParser = await DataDictionaryService.GetFormElementAsync(elementName);
        var action = actionContext switch
        {
            ActionSource.GridTable => dicParser.Options.GridTableActions[actionName],
            ActionSource.GridToolbar => dicParser.Options.GridToolbarActions[actionName],
            ActionSource.FormToolbar => dicParser.Options.FormToolbarActions[actionName],
            ActionSource.Field => dicParser.Fields[fieldName].Actions[actionName],
            _ => throw new ArgumentOutOfRangeException(nameof(actionContext), actionContext, null)
        };

        action.SetVisible(visibility);
        await DataDictionaryService.InsertOrReplaceAsync(dicParser);

        return true;
    }

    public Dictionary<string, string> GetFieldList(FormElement formElement)
    {
        var dicFields = new Dictionary<string, string>
        {
            { string.Empty, StringLocalizer["--Select--"] }
        };

        if (formElement == null)
            return dicFields;

        foreach (var field in formElement.Fields)
            dicFields.Add(field.Name, field.Name);

        return dicFields;
    }

    public async Task<Dictionary<string, string>> GetFieldList(string elementName)
    {
        if (string.IsNullOrWhiteSpace(elementName))
            return GetFieldList((FormElement)null);

        var formElement = await DataDictionaryService.GetFormElementAsync(elementName);
        return GetFieldList(formElement);
    }

}