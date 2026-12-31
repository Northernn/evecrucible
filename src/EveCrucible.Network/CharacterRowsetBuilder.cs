using EveCrucible.Python;

namespace EveCrucible.Network;

public static class CharacterRowsetBuilder
{
    public static PyObjectEx BuildEmptyCharacterRowset()
    {
        var columns = new PyList(
        [
            new PyTuple([new PyString("characterID"), new PyInt(0x03)]),
            new PyTuple([new PyString("characterName"), new PyInt(0x82)]),
            new PyTuple([new PyString("deletePrepareDateTime"), new PyInt(0x40)]),
            new PyTuple([new PyString("gender"), new PyInt(0x0B)]),
            new PyTuple([new PyString("typeID"), new PyInt(0x03)]),
        ]);

        var descriptorHeader = new PyTuple(
        [
            new PyTuple([new PyToken("blue.DBRowDescriptor")]),
            new PyTuple([columns]),
        ]);

        var descriptor = new PyObjectEx(
            isType2: false,
            header: descriptorHeader,
            listData: [],
            dictData: new Dictionary<PyRep, PyRep>());

        var rowsetHeader = new PyTuple(
        [
            new PyTuple([new PyToken("dbutil.CRowset")]),
            new PyDict(new Dictionary<PyRep, PyRep>
            {
                [new PyString("header")] = descriptor,
            }),
        ]);

        return new PyObjectEx(
            isType2: true,
            header: rowsetHeader,
            listData: [],
            dictData: new Dictionary<PyRep, PyRep>());
    }
}
