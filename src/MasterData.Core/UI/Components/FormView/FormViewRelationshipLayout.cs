#nullable disable warnings
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using JJConsulting.Html;
using JJConsulting.Html.Bootstrap.Components;
using JJConsulting.Html.Bootstrap.Extensions;
using JJConsulting.Html.Bootstrap.Models;
using JJConsulting.Html.Extensions;
using JJMasterData.Commons.Data.Entity.Models;
using JJMasterData.Core.DataDictionary.Models;
using JJMasterData.Core.DataDictionary.Models.Actions;
using JJMasterData.Core.DataManager.Models;

namespace JJMasterData.Core.UI.Components;

internal sealed class FormViewRelationshipLayout(
    JJFormView parentFormView,
    List<FormElementRelationship> relationships,
    FormStateData parentFormState)
{
    public async Task<ComponentResult> GetRelationshipsResult()
    {
        var relationshipsDiv = new HtmlBuilder(HtmlTag.Div);

        if (relationships.Any(r => r.Panel.Layout is PanelLayout.Tab))
        {
            var tabNavResult = await GetTabRelationshipsResult();

            if (tabNavResult is RenderedComponentResult renderedComponentResult)
            {
                relationshipsDiv.Append((HtmlBuilder?)renderedComponentResult.HtmlBuilder);
            }
            else
            {
                return tabNavResult;
            }
        }

        foreach (var relationship in relationships.Where(r => r.Panel.Layout is not PanelLayout.Tab))
        {
            var relationshipResult = await GetRelationshipResult(relationship);

            if (relationshipResult is RenderedComponentResult renderedComponentResult)
            {
                var panel = GetNonTabRelationshipPanelHtml(relationship, renderedComponentResult.HtmlBuilder);
                relationshipsDiv.Append(panel);
            }
            else
            {
                return relationshipResult;
            }
        }

        return new RenderedComponentResult(relationshipsDiv);
    }


    private async Task<ComponentResult> GetTabRelationshipsResult()
    {
        var tabNav = new JJMasterDataTabNav(parentFormView.CurrentContext,
            $"relationships-tab-nav-{parentFormView.DataPanel.Name}")
        {
            Style = parentFormView.FormElement.Options.Form.TabsStyle
        };

        foreach (var relationship in relationships.Where(r => r.Panel.Layout is PanelLayout.Tab))
        {
            var relationshipResult = await GetRelationshipResult(relationship);

            if (relationshipResult is RenderedComponentResult renderedComponentResult)
            {
                tabNav.ListTab.Add(new NavContent
                {
                    Title = GetExpressionValue(relationship.Panel.Title),
                    Icon = relationship.Panel.Icon,
                    Content = renderedComponentResult.HtmlBuilder
                });
            }
            else
            {
                return relationshipResult;
            }
        }

        return new RenderedComponentResult(tabNav.GetHtmlBuilder());
    }

    private string GetExpressionValue(string? expression)
    {
        var value = parentFormView
            .ExpressionsService.GetExpressionValue(expression,
            parentFormState
            )?.ToString() ?? string.Empty;

        return parentFormView.Localizer[value];
    }

    private HtmlBuilder? GetNonTabRelationshipPanelHtml(FormElementRelationship relationship, HtmlBuilder? content)
    {
        switch (relationship.Panel.Layout)
        {
            case PanelLayout.Collapse:
                var collapse = new JJMasterDataCollapsePanel(parentFormView.CurrentContext)
                {
                    Name = $"{relationship.ElementRelationship?.ChildElement ?? parentFormView.Name}-collapse-panel",
                    Title = GetExpressionValue(relationship.Panel.Title),
                    SubTitle = GetExpressionValue(relationship.Panel.SubTitle),
                    Content = content,
                    Color = relationship.Panel.Color,
                    TitleIcon = relationship.Panel.Icon.HasValue ? new JJIcon(relationship.Panel.Icon.Value) : null,
                    ExpandedByDefault = relationship.Panel.ExpandedByDefault,
                    CssClass = relationship.Panel.CssClass
                };

                return collapse.GetHtmlBuilder();
            case PanelLayout.Card:
                var panel = new JJCard
                {
                    Name = $"{relationship.Id}-card",
                    Title = GetExpressionValue(relationship.Panel.Title),
                    SubTitle = GetExpressionValue(relationship.Panel.SubTitle),
                    Color = relationship.Panel.Color,
                    Icon = relationship.Panel.Icon,
                    Content = content,
                    CssClass = relationship.Panel.CssClass
                };

                return panel.GetHtmlBuilder();
            case PanelLayout.NoDecoration:
                var title = GetExpressionValue(relationship.Panel.Title);
                var div = new HtmlBuilder(HtmlTag.Div);
                div.WithCssClass(relationship.Panel.CssClass);
            {       
                var htmlTitle = new JJTitle
                {
                    Title = title,
                    Icon = relationship.Panel.Icon,
                    Size = HeadingSize.H3
                };
                div.AppendComponent(htmlTitle);
            }
                div.Append(content);

                return div;
            default:
                return null;
        }
    }

    private async Task<ComponentResult> GetRelationshipResult(FormElementRelationship relationship)
    {
        if (relationship.IsParent)
            return new RenderedComponentResult(await parentFormView.GetParentPanelHtmlAtRelationship(relationship));

        var childFormView =
            await parentFormView.ComponentFactory.FormView.CreateAsync(relationship.ElementRelationship!
                .ChildElement);
        childFormView.FormElement.ParentName = parentFormView.FormElement.ParentName ?? parentFormView.FormElement.Name;


        //Previne bug do Bola qndo a ação é um plugin sendo executado (setorcacao)
        if (parentFormView.CurrentAction is PluginAction)
            childFormView.CurrentActionMap = null;

        var relationValues = GetRelationValues(relationship);

        switch (relationship.ViewType)
        {
            case RelationshipViewType.Insert:
            case RelationshipViewType.Update:
            case RelationshipViewType.View:
            {
                await ConfigureOneToOneFormView(childFormView, relationship, relationValues);
                break;
            }
            case RelationshipViewType.List:
            {
                await ConfigureOneToManyFormView(childFormView,relationship, relationValues);
                break;
            }
        }
        
        var isSaveAction = childFormView.CurrentAction is SaveAction or GridSaveAction;
        var result = await childFormView.GetFormResultAsync();

        //Previne bug do Alex de um pai depender dos valores filho.
        if (isSaveAction)
            await parentFormView.RefreshFormStateData();

        return result;
    }

    private Dictionary<string, object> GetRelationValues(FormElementRelationship relationship)
    {
        var relationValues = new Dictionary<string, object>(StringComparer.InvariantCultureIgnoreCase);

        foreach (var column in relationship.ElementRelationship!.Columns)
        {
            if (parentFormState.Values.TryGetValue(column.PkColumn, out var value) && value is not null)
                relationValues[column.FkColumn] = value;
        }

        return relationValues;
    }

    private async Task ConfigureOneToManyFormView
    (   JJFormView childFormView,
        FormElementRelationship relationship,
        Dictionary<string, object?> relationValues)
    {
        childFormView.RelationshipType = RelationshipType.OneToMany;
        
        childFormView.ShowTitle = false;
        childFormView.GridView.ShowAsCard = relationship.Panel.Layout is not (PanelLayout.Card or PanelLayout.Collapse);
        childFormView.UserValues = new Dictionary<string, object?>(parentFormView.UserValues);
        
        if(childFormView.CurrentAction is null)
            childFormView.PageState = PageState.List;
        
        childFormView.RelationValues = new Dictionary<string, object>(relationValues, StringComparer.InvariantCultureIgnoreCase);
        await childFormView.GridView.Filter.ApplyCurrentFilter(relationValues);
        
        var panelState = parentFormView.DataPanel.PageState;
        
        var isDisabled = IsRelationshipDisabled(relationship);
        var isEditing = panelState is PageState.Insert or PageState.Update;
        
        if (parentFormView.PageState is PageState.View || isDisabled || isEditing)
            childFormView.DisableActionsAtViewMode();
    }

    private async Task ConfigureOneToOneFormView(JJFormView childFormView,
        FormElementRelationship relationship, Dictionary<string, object?> relationValues)
    {
        childFormView.UserValues = new Dictionary<string, object?>(parentFormView.UserValues);

        Dictionary<string, object?>? childValues = null;
        if (relationValues.Count > 0 && relationship.ViewType is RelationshipViewType.Update or RelationshipViewType.View)
        {
            var pageState = relationship.ViewType is RelationshipViewType.View ? PageState.View : PageState.Update;
            var queryFilter = await childFormView.GridView.FieldValuesService.MergeWithDefaultValuesAsync(
                childFormView.FormElement, new FormStateData(relationValues, childFormView.UserValues, pageState));
            childValues =
                await parentFormView.EntityRepository.GetFieldsAsync(childFormView.FormElement, queryFilter!);
        }
        
        childFormView.RelationshipType = RelationshipType.OneToOne;

        var containsPanelState = childFormView.DataPanel.ContainsPanelState();
        var isDisabled = IsRelationshipDisabled(relationship);
        
        if (relationship.ViewType is RelationshipViewType.View ||
            parentFormView.PageState is PageState.View || isDisabled)
        {
            childFormView.PageState = PageState.View;
        }
        else
        {
            childFormView.PageState = childValues is not null ? PageState.Update : PageState.Insert;

            if (childValues is not null)
            {
                if (!containsPanelState)
                {
                    childFormView.DataPanel.PageState = relationship.EditModeOpenByDefault ? childFormView.PageState: PageState.View;
                }
            }
            else
                childFormView.DataPanel.PageState = PageState.Insert;
        }
        
        childFormView.RelationValues = new Dictionary<string, object>(relationValues, StringComparer.InvariantCultureIgnoreCase);
        childFormView.ShowTitle = false;

        if (childValues is not null)
            childFormView.DataPanel.Values = childValues;
        
        childFormView.DataPanel.RenderPanelGroup = containsPanelState;
        childFormView.DataPanel.FormUI = childFormView.FormElement.Options.Form;
    }

    private bool IsRelationshipDisabled(FormElementRelationship relationship) => !parentFormView.ExpressionsService.GetBoolValue(relationship.Panel.EnableExpression, parentFormState);
}
