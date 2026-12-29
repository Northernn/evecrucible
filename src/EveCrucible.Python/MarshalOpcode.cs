namespace EveCrucible.Python;

public enum MarshalOpcode : byte
{
    Header = 0x7E,
    None = 0x01,
    // Verify the exact Crucible byte values against evemu_Crucible before connecting a real client:
    Int64 = 0x03,
    Int32 = 0x04,
    Int16 = 0x05,
    Int8 = 0x06,
    Int0 = 0x07,
    Int1 = 0x08,
    Real = 0x09,
    RealZero = 0x0A,
    Buffer = 0x0C,
    StringEmpty = 0x0E,
    StringChar = 0x0F,
    StringTable = 0x10,
    WStringEmpty = 0x11,
    WStringChar = 0x12,
    String = 0x13,
    WString = 0x14,
    VarLenString = 0x15,
    TupleEmpty = 0x16,
    TupleOne = 0x17,
    ListEmpty = 0x18,
    ListOne = 0x19,
    Tuple = 0x1A,
    List = 0x1B,
    Dict = 0x1C,
    Object = 0x1D,
    ObjectEx1 = 0x1E,
    ObjectEx2 = 0x1F,
    SubStruct = 0x22,
    SubStream = 0x23,
    ChecksumedStream = 0x24,
    BoolTrue = 0x26,
    BoolFalse = 0x27,

    SaveMask = 0x40,
    UnknownMask = 0x80
}
