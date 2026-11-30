#nullable disable warnings
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Fluid;
using Fluid.Values;
using JJConsulting.Html;
using JJConsulting.Html.Extensions;
using JJMasterData.Commons.Util;
using JJMasterData.Core.DataDictionary.Models;
using JJMasterData.Core.UI.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace JJMasterData.Core.Html.Templates;

public static class HtmlTemplateOptions
{
    internal const string ServiceProviderKey = "ServiceProvider";
    internal const string FormElementKey = "FormElement";
    internal const string FormElementFieldKey = "_FormElementField";
    internal const string FormValuesKey = "FormValues";

    public static readonly TemplateOptions Value;

    static HtmlTemplateOptions()
    {
        Value = new TemplateOptionsBuilder()
            .WithModelNamesComparer(StringComparer.OrdinalIgnoreCase)
            .WithGlobalValue("isNullOrWhiteSpace", IsNullOrWhiteSpace)
            .WithGlobalValue("isNullOrEmpty", IsNullOrEmpty)
            .WithGlobalValue("substring", Substring)
            .WithGlobalValue("capitalize", Capitalize)
            .WithGlobalValue("formatDate", FormatDate)
            .WithGlobalValue("trim", Trim)
            .WithGlobalValue("trimStart", TrimStart)
            .WithGlobalValue("trimEnd", TrimEnd)
            .WithGlobalValue("table", Table)
            .WithGlobalValue("dateAsText", DateAsText)
            .WithGlobalValue("urlPath", UrlPath)
            .WithGlobalValue("appUrl", AppUrl)
            .WithGlobalValue("localize", Localize)
            .WithGlobalValue("getFileUrl", GetFileUrl)
            .WithGlobalValue("isImage", IsImage)
            .Build();
    }
    
    private static readonly FunctionValue DateAsText = FunctionValue.Create((args, context) =>
    {
        var dateFormatter = GetRequiredService<RelativeDateFormatter>(context);
        var dateArg = args.At(0).ToStringValue(context);

        if (DateTime.TryParse(dateArg, out var date))
        {
            var phrase = dateFormatter.ToRelativeString(date);
            return StringValue.Create(phrase);
        }

        return StringValue.Empty;
    });

    private static readonly FunctionValue Localize = FunctionValue.Create((args, context) =>
    {
        var stringLocalizer = GetRequiredService<IStringLocalizer<MasterDataResources>>(context);
        var firstArg = args.At(0).ToStringValue(context);
        var localizerArgs = args.Values.Skip(1).Select(v => v.ToStringValue(context)).ToArray();
        var localizedString = stringLocalizer[firstArg, localizerArgs];

        return StringValue.Create(localizedString);
    });

    private static readonly FunctionValue UrlPath = FunctionValue.Create((_, context) =>
    {
        var httpContextAccessor = GetRequiredService<IHttpContextAccessor>(context);
        return StringValue.Create(httpContextAccessor.HttpContext?.Request.GetApplicationPath());
    });

    private static readonly FunctionValue AppUrl = FunctionValue.Create((_, context) =>
    {
        var httpContextAccessor = GetRequiredService<IHttpContextAccessor>(context);
        return StringValue.Create(httpContextAccessor.HttpContext?.Request.GetApplicationUri());
    });

    private static readonly FunctionValue GetFileUrl = FunctionValue.Create((args, context) =>
    {
        if (!TryGetAmbientValue<FormElement>(context, FormElementKey, out var formElement) ||
            !TryGetAmbientValue<FormElementField>(context, FormElementFieldKey, out var field) ||
            !TryGetAmbientValue<Dictionary<string, object?>>(context, FormValuesKey, out var values) ||
            field.DataFile is null)
        {
            return StringValue.Empty;
        }

        var fileName = args.At(0).ToStringValue(context);
        if (string.IsNullOrWhiteSpace(fileName))
            return StringValue.Empty;

        if(values.Count == 0)
            return StringValue.Empty;
        
        var fileDownloaderFactory = GetRequiredService<FileDownloaderFactory>(context);
        var url = fileDownloaderFactory
            .Create(formElement, field, values, fileName)
            .GetDownloadUrl();
        
        return StringValue.Create(url);
    });

    private static readonly FunctionValue FormatDate = FunctionValue.Create((args, context) =>
    {
        var obj = args.At(0).ToStringValue(context);
        var format = args.At(1).ToStringValue(context);

        return StringValue.Create(DateTime.TryParse(obj, out var dt) ? dt.ToString(format) : obj);
    });

    private static readonly FunctionValue Trim = FunctionValue.Create((args, context) =>
    {
        var str = args.At(0).ToStringValue(context);

        return StringValue.Create(str.Trim());
    });

    private static readonly FunctionValue TrimStart = FunctionValue.Create((args, context) =>
    {
        var str = args.At(0).ToStringValue(context);

        return StringValue.Create(str.TrimStart());
    });

    private static readonly FunctionValue TrimEnd = FunctionValue.Create((args, context) =>
    {
        var str = args.At(0).ToStringValue(context);

        return StringValue.Create(str.TrimEnd());
    });

    private static readonly FunctionValue IsNullOrEmpty = FunctionValue.Create((args, context) =>
    {
        var str = args.At(0).ToStringValue(context);
        return BooleanValue.Create(string.IsNullOrEmpty(str));
    });

    private static readonly FunctionValue IsNullOrWhiteSpace = FunctionValue.Create((args, context) =>
    {
        var str = args.At(0).ToStringValue(context);
        return BooleanValue.Create(string.IsNullOrWhiteSpace(str));
    });

    private static readonly FunctionValue IsImage = FunctionValue.Create((args, context) =>
    {
        var fileName = args.At(0).ToStringValue(context);
        return BooleanValue.Create(IsImageFile(fileName));
    });

    private static readonly FunctionValue Capitalize = FunctionValue.Create((args, context) =>
    {
        var str = args.At(0).ToStringValue(context);
        return StringValue.Create(CultureInfo.CurrentCulture.TextInfo.ToTitleCase(str?.ToLower() ?? string.Empty));
    });

    private static readonly FunctionValue Substring = FunctionValue.Create((args, context) =>
    {
        if (args.Count < 2)
        {
            return StringValue.Create("Error: Not enough arguments");
        }

        var str = args.At(0).ToObjectValue(context).ToString()!;
        if (!int.TryParse(args.At(1).ToStringValue(context), out var startIndex))
        {
            return StringValue.Create("Error: Invalid start index");
        }

        int length = 0;

        if (args.Count > 2 && !int.TryParse(args.At(2).ToStringValue(context), out length))
        {
            return StringValue.Create("Error: Invalid length");
        }

        var substring = args.Count > 2
            ? str.Substring(startIndex, length)
            : str.Substring(startIndex);

        return StringValue.Create(substring);
    });

    private static readonly FunctionValue Table = FunctionValue.Create((args, context) =>
    {
        var arrayValue = args.At(0).ToObjectValue(context) as object[];

        if (arrayValue == null || arrayValue.Length == 0)
            return StringValue.Empty;

        var dataSource = arrayValue
            .Select(v => (IFluidIndexable)v)
            .ToList();

        var headers = dataSource[0].Keys;

        var builder = new HtmlBuilder(HtmlTag.Div)
            .WithCssClass("table-responsive");

        builder.Append(HtmlTag.Table, table =>
        {
            table.WithCssClass("table table-striped table-hover");

            table.Append(HtmlTag.Thead, thead =>
            {
                thead.Append(HtmlTag.Tr, tr =>
                {
                    foreach (var header in headers)
                    {
                        tr.Append(HtmlTag.Th, th => th.AppendText(header));
                    }
                });
            });

            table.Append(HtmlTag.Tbody, tbody =>
            {
                foreach (var row in dataSource)
                {
                    tbody.Append(HtmlTag.Tr, tr =>
                    {
                        foreach (var header in headers)
                        {
                            tr.Append(HtmlTag.Td, td =>
                            {
                                if (row.TryGetValue(header, out var value))
                                {
                                    td.AppendText(value?.ToStringValue(context));
                                }
                                else
                                {
                                    td.AppendText("");
                                }
                            });
                        }
                    });
                }
            });
        });

        return StringValue.Create(builder.ToString(), encode: false);
    });

    private static bool IsImageFile(string? fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName))
            return false;

        return Path.GetExtension(fileName).ToLowerInvariant() switch
        {
            ".png" => true,
            ".jpg" => true,
            ".jpeg" => true,
            _ => false
        };
    }

    private static T GetRequiredService<T>(TemplateContext context) where T : notnull
    {
        if (!TryGetAmbientValue<IServiceProvider>(context, ServiceProviderKey, out var serviceProvider))
            throw new InvalidOperationException("Service provider not available in HTML template context.");

        return serviceProvider.GetRequiredService<T>();
    }

    private static bool TryGetAmbientValue<T>(TemplateContext context, string key, out T value)
    {
        if (context.AmbientValues.TryGetValue(key, out var ambientValue) && ambientValue is T typedValue)
        {
            value = typedValue;
            return true;
        }

        value = default!;
        return false;
    }
}
