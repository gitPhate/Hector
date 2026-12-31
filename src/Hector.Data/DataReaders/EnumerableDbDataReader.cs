using FastMember;
using Hector.Reflection;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Reflection;

namespace Hector.Data.DataReaders;

// credits: https://stackoverflow.com/a/2258448/4499267
// Later understood that a DataReader is always about enumeration and moved to DbDataReader

public class EnumerableDbDataReader<T> : DbDataReader
{
    protected readonly TypeAccessor _typeAccessor;
    protected readonly IEnumerator _enumerator;
    protected readonly Type _type;
    protected readonly OrderedDictionary<string, PropertyInfo> _members = [];

    protected bool _isClosed = false;
    protected object? _currentObject;

    private bool? _hasRows;
    private bool _isFirstItemPending;

    public EnumerableDbDataReader(IEnumerable<T> values)
        : this(typeof(T), values)
    {
    }

    public EnumerableDbDataReader(Type type, IEnumerable values)
    {
        _type = type;
        _members = GetMembers();
        _typeAccessor = TypeAccessor.Create(_type);
        _enumerator = values.GetEnumerator();
    }

    protected virtual OrderedDictionary<string, PropertyInfo> GetMembers() =>
        new(_type.GetHierarchicalOrderedPropertyList().Select(x => KeyValuePair.Create(x.Name, x)));

    public override bool Read()
    {
        // HasRows may already have moved onto the first item
        bool returnValue = _isFirstItemPending ? _hasRows == true : _enumerator.MoveNext();
        _isFirstItemPending = false;
        _hasRows ??= returnValue;
        _currentObject = returnValue ? _enumerator.Current : _type.IsValueType ? Activator.CreateInstance(_type) : null;
        return returnValue;
    }

    public override object GetValue(int ordinal) => _typeAccessor[_currentObject, _members.GetAt(ordinal).Key] ?? DBNull.Value;

    public override int FieldCount => _members.Count;

    public override object this[int ordinal] => GetValue(ordinal);

    public override object this[string name] => GetValue(GetOrdinal(name));

    public override int Depth => throw new NotSupportedException();

    public override bool IsClosed => _isClosed;

    public override int RecordsAffected => -1;

    public override bool HasRows
    {
        get
        {
            if (_hasRows is null)
            {
                _hasRows = _enumerator.MoveNext();
                _isFirstItemPending = true;
            }

            return _hasRows.Value;
        }
    }

    public override bool GetBoolean(int i) => (bool)GetValue(i);

    public override byte GetByte(int i) => (byte)GetValue(i);

    public override long GetBytes(int ordinal, long dataOffset, byte[]? buffer, int bufferOffset, int length)
    {
        if (GetValue(ordinal) is not byte[] value)
        {
            return 0L;
        }

        byte[] data =
            value
            .Skip((int)dataOffset)
            .Take(length)
            .ToArray();

        Array.Copy(data, 0, buffer ?? [], bufferOffset, data.Length);

        return data.Length;
    }

    public override char GetChar(int i) => (char)GetValue(i);

    public override long GetChars(int ordinal, long dataOffset, char[]? buffer, int bufferOffset, int length)
    {
        if (IsDBNull(ordinal))
        {
            return 0L;
        }

        string value = GetString(ordinal);
        string subStr = value.SafeSubstring((int)dataOffset, Math.Min(length, value.Length));

        Array.Copy(subStr.ToCharArray(), 0, buffer ?? [], bufferOffset, subStr.Length);

        return subStr.Length;
    }

    public override string GetDataTypeName(int i) => GetFieldType(i).Name;

    public override DateTime GetDateTime(int i) => (DateTime)GetValue(i);

    public override decimal GetDecimal(int i) => (decimal)GetValue(i);

    public override double GetDouble(int i) => (double)GetValue(i);

    [return: DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicFields | DynamicallyAccessedMemberTypes.PublicProperties)]
    public override Type GetFieldType(int i) => _members.GetAt(i).Value.PropertyType;

    public override float GetFloat(int i) => (float)GetValue(i);

    public override Guid GetGuid(int i) => (Guid)GetValue(i);

    public override short GetInt16(int i) => (short)GetValue(i);

    public override int GetInt32(int i) => (int)GetValue(i);

    public override long GetInt64(int i) => (long)GetValue(i);

    public override string GetName(int i) => _members.GetAt(i).Key;

    public override int GetOrdinal(string name)
    {
        int ordinal = _members.IndexOf(name);

        return ordinal >= 0 ? ordinal : throw UnknownName(name);
    }

    protected static IndexOutOfRangeException UnknownName(string name) =>
        new($"No field or property named '{name}' found");

    public override string GetString(int ordinal) => (string)GetValue(ordinal);

    public override int GetValues(object[] values)
    {
        int i = 0;
        for (; i < _members.Count; i++)
        {
            if (values.Length <= i)
            {
                return i;
            }
            values[i] = GetValue(i);
        }
        return i;
    }

    public override bool IsDBNull(int ordinal) => GetValue(ordinal) is DBNull;

    public override bool NextResult() => false;

    public override void Close() => _isClosed = true;

    public override IEnumerator GetEnumerator() => _members.GetEnumerator();

    public override DataTable? GetSchemaTable()
    {
        DataTable dt = new();
        dt.BeginLoadData();

        foreach (PropertyInfo field in _members.Values)
        {
            dt.Columns.Add(new DataColumn(field.Name, field.PropertyType.GetNonNullableType()));
        }

        dt.EndLoadData();
        dt.AcceptChanges();

        return dt;
    }
}
