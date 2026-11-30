using System;
using System.Collections.Generic;
using Fluid;
using Fluid.Values;

namespace JJMasterData.Core.Html.Templates;

internal sealed class HtmlTemplateContext : TemplateContext
{
    public HtmlTemplateContext(IServiceProvider serviceProvider, Dictionary<string, object> values) : base(HtmlTemplateOptions.Value)
    {
        foreach (var (name, value) in values)
            SetValue(name, FluidValue.Create(value, Options));

        AmbientValues[HtmlTemplateOptions.ServiceProviderKey] = serviceProvider;
    }
}