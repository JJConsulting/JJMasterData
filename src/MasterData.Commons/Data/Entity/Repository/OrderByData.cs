#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using JJMasterData.Commons.Data.Entity.Models;

namespace JJMasterData.Commons.Data.Entity.Repository;

public class OrderByData
{
    private readonly Dictionary<string, OrderByDirection> _fields = new();

    public bool Any() => _fields.Count > 0;
    
    public string ToQueryParameter()
    {
        var queryParameter = new StringBuilder();
        
        foreach (var field in _fields)
        {
            if (queryParameter.Length > 0)
            {
                queryParameter.Append(',');
            }

            queryParameter.Append($"{field.Key} {field.Value.GetSqlString()}");
        }

        return queryParameter.ToString();
    }
    
    public OrderByData AddOrReplace(string fieldName, OrderByDirection direction)
    {
        _fields[fieldName] = direction;
        return this;
    }

    /// <summary>
    /// Appends a field only if it is not already ordered, preserving existing directions and priority.
    /// </summary>
    public OrderByData AddIfMissing(string fieldName, OrderByDirection direction)
    {
        foreach (var existingField in _fields.Keys)
        {
            if (string.Equals(existingField, fieldName, StringComparison.OrdinalIgnoreCase))
                return this;
        }

        _fields.Add(fieldName, direction);
        return this;
    }
    
    public static OrderByData FromString(string? orderByString)
    {
        var orderByData = new OrderByData();
        if (!string.IsNullOrEmpty(orderByString))
            orderByData.Set(orderByString);

        return orderByData;
    }

    public bool Validate(ElementFieldList elementFields)
    {
        if (_fields.Count == 0)
            return true;

        foreach (var field in _fields)
        {
            if (!elementFields.ContainsKey(field.Key))
                return false;
        }

        return true;
    }

    public void Set(string? orderBy)
    {
        _fields.Clear();
        
        if (orderBy == null || string.IsNullOrEmpty(orderBy))
        {
            return;
        }

        var fields = orderBy.Split(',');

        foreach (var field in fields)
        {
            var fieldParts = field.Split(' ');
            
            var directionStr = nameof(OrderByDirection.Asc);
            
            if(fieldParts.Length == 2)
                directionStr = fieldParts[1].ToUpperInvariant();

            var fieldName = fieldParts[0];

            var direction = ParseDirection(directionStr);

            _fields[fieldName] = direction;
        }
    }

    /// <summary>
    /// Sorts in-memory rows by the configured fields. Field names are matched case-insensitively,
    /// null values come first in ascending order and fields absent from the rows are ignored.
    /// </summary>
    public List<Dictionary<string, object?>> Sort(IEnumerable<Dictionary<string, object?>> rows)
    {
        IOrderedEnumerable<Dictionary<string, object?>>? ordered = null;

        foreach (var field in _fields)
        {
            var fieldName = field.Key;
            object? GetFieldValue(Dictionary<string, object?> row) => GetValue(row, fieldName);

            if (ordered is null)
            {
                ordered = field.Value == OrderByDirection.Asc
                    ? rows.OrderBy(GetFieldValue, RowValueComparer.Instance)
                    : rows.OrderByDescending(GetFieldValue, RowValueComparer.Instance);
            }
            else
            {
                ordered = field.Value == OrderByDirection.Asc
                    ? ordered.ThenBy(GetFieldValue, RowValueComparer.Instance)
                    : ordered.ThenByDescending(GetFieldValue, RowValueComparer.Instance);
            }
        }

        return (ordered ?? rows).ToList();
    }

    private static object? GetValue(Dictionary<string, object?> row, string fieldName)
    {
        if (row.TryGetValue(fieldName, out var value))
            return value;

        foreach (var entry in row)
        {
            if (string.Equals(entry.Key, fieldName, StringComparison.OrdinalIgnoreCase))
                return entry.Value;
        }

        return null;
    }

    private sealed class RowValueComparer : IComparer<object?>
    {
        public static readonly RowValueComparer Instance = new();

        public int Compare(object? x, object? y)
        {
            var xIsNull = x is null or DBNull;
            var yIsNull = y is null or DBNull;

            if (xIsNull || yIsNull)
                return xIsNull == yIsNull ? 0 : xIsNull ? -1 : 1;

            if (x!.GetType() == y!.GetType() && x is IComparable comparable)
                return comparable.CompareTo(y);

            return string.Compare(
                Convert.ToString(x, CultureInfo.InvariantCulture),
                Convert.ToString(y, CultureInfo.InvariantCulture),
                StringComparison.CurrentCulture);
        }
    }

    private static OrderByDirection ParseDirection(string directionStr)
    {
        return directionStr.ToLowerInvariant() switch
        {
            "asc" => OrderByDirection.Asc,
            "desc" => OrderByDirection.Desc,
            _ => throw new ArgumentException("Invalid OrderBy direction.")
        };
    }
}
