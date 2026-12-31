namespace Hector.Data.DataReaders;

public class ArrayDbDataReader<T>(T[] values) : EnumerableDbDataReader<T>(values)
{
    private int _index = 0;
    private readonly T[] _items = values;

    public override bool HasRows => _items.Length > 0;

    public override bool Read()
    {
        bool result = _index < _items.Length;
        _currentObject = result ? _items[_index++] : default;
        return result;
    }
}
