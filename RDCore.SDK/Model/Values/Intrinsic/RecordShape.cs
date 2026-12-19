using RDCore.SDK.Model.Symbols.Abstract;
using RDCore.SDK.Model.Symbols.VBProject;
using RDCore.SDK.Model.Types;
using RDCore.SDK.Model.Types.Abstract;
using RDCore.SDK.Model.Values.Runtime;
using System.Collections.Immutable;
using System.Runtime.CompilerServices;

namespace RDCore.SDK.Model.Values.Intrinsic;

/// <summary>
/// Where each field of a record of a <see cref="VBUserDefinedType"/> is held in its <see cref="ValueBlock"/>: a field of a fixed-width intrinsic type as
/// bytes of the block, a nested record inline, as its own shape lays it out, and any other field in a reference slot of the block.
/// </summary>
/// <remarks>
/// <para>
/// The bytes of a block are laid out by the shape in declaration order, a bytes field at an offset aligned to its own width and a nested record at a
/// multiple of 8. They are not the record's memory image (<see cref="VBUserDefinedTypeLayout"/>), which depends on the pointer width and on the lengths
/// of fixed-size array fields: a shape is one per type, so that an offset into the bytes is a constant for the type.
/// </para>
/// <para>
/// A field is held as bytes when its type is <c>Byte</c>, <c>Integer</c>, <c>Boolean</c>, <c>Long</c>, <c>LongLong</c>, <c>LongPtr</c>, <c>Single</c>,
/// <c>Double</c>, <c>Currency</c>, <c>Date</c> or an <c>Enum</c>. A <c>String</c>, fixed-length or not, an object, a <c>Variant</c>, an array of either
/// kind and a <c>Decimal</c> are held in a reference slot, as the typed value a field of the type holds.
/// </para>
/// </remarks>
public sealed class RecordShape
{
    // the shape of each type, by the symbol that declares it; a shape is made under the lock, and read without it.
    private static readonly ConditionalWeakTable<Symbol, RecordShape> Shapes = new();
    private static readonly Lock Making = new();

    // the bytes field at each place, the fields of the records it nests included, as its offset in the record's bytes and its encoding: None at a place that
    // is not a bytes field.
    private readonly (int Offset, RecordFieldEncoding Encoding)[] _bytesAt;

    private RecordShape(VBUserDefinedType type, ImmutableArray<RecordShapeField> fields, int byteSize, int slotCount, int placeCount)
    {
        Type = type;
        Fields = fields;
        ByteSize = byteSize;
        SlotCount = slotCount;
        PlaceCount = placeCount;
        _bytesAt = new (int, RecordFieldEncoding)[placeCount];
        foreach (var field in fields)
        {
            if (field.Kind == RecordFieldKind.Bytes)
            {
                _bytesAt[field.Place] = (field.Offset, field.Encoding);
            }
            else if (field.Nested is { } nested)
            {
                for (var place = 0; place < nested.PlaceCount; place++)
                {
                    if (nested._bytesAt[place] is { Encoding: not RecordFieldEncoding.None } inner)
                    {
                        _bytesAt[field.NestedPlace + place] = (field.Offset + inner.Offset, inner.Encoding);
                    }
                }
            }
        }
    }

    /// <summary>
    /// The shape of the records of <paramref name="type"/>, made once for the symbol that declares the type and the members it is made of.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A type is one type wherever a declaration names it: each <see cref="VBUserDefinedType"/> of one <see cref="VBUserDefinedType.Symbol"/> and the same
    /// <see cref="VBUserDefinedType.Members"/> has the same shape, so that a record let a record of its type declared elsewhere copies its bytes at once
    /// (<see cref="VBUserDefinedTypeValue.TryLetFrom"/>). The symbol holds the shape, which lives as long as the symbol does, and holds one at a time: a
    /// type of the same symbol made of other members has a shape made of its own members, which replaces the one held. A type declared before its fields
    /// were bound, and one whose declaration was edited, are types of symbols of their own, each with its own shape.
    /// </para>
    /// <para>
    /// A record nested in a record of the type is laid out by the nested type's own shape. A field whose type is one whose shape is being made, a cycle no
    /// record can hold, is held in a reference slot.
    /// </para>
    /// </remarks>
    /// <param name="type">The user-defined type.</param>
    /// <returns>The type's shape.</returns>
    public static RecordShape Of(VBUserDefinedType type)
        => Shapes.TryGetValue(type.Symbol, out var shape) && shape.IsShapeOf(type) ? shape : Made(type, nesting: null);

    // the shape of type, made unless another thread made it first; nesting holds the types whose shapes are being made, which a nested type's shape
    // takes in.
    private static RecordShape Made(VBUserDefinedType type, HashSet<VBUserDefinedType>? nesting)
    {
        lock (Making)
        {
            if (Shapes.TryGetValue(type.Symbol, out var shape) && shape.IsShapeOf(type))
            {
                return shape;
            }

            nesting ??= [];
            _ = nesting.Add(type);
            shape = Make(type, nesting);
            _ = nesting.Remove(type);
            Shapes.AddOrUpdate(type.Symbol, shape);
            return shape;
        }
    }

    // a shape is the shape of a type of its symbol made of the same members, which a record of the type has as its type.
    private bool IsShapeOf(VBUserDefinedType type)
        => ReferenceEquals(Type, type) || (Type.Members == type.Members && Type.GetType() == type.GetType());

    /// <summary>
    /// The type whose records the shape lays out: the first of the types that share the shape.
    /// </summary>
    public VBUserDefinedType Type { get; }

    /// <summary>
    /// Where each field of the type is held, in declaration order.
    /// </summary>
    public ImmutableArray<RecordShapeField> Fields { get; }

    /// <summary>
    /// How many bytes a record of the type holds, the bytes of the records it nests included.
    /// </summary>
    public int ByteSize { get; }

    /// <summary>
    /// How many reference slots a record of the type holds, the slots of the records it nests included.
    /// </summary>
    public int SlotCount { get; }

    /// <summary>
    /// How many places a record of the type has for what is made of its fields on first need: one per field, and the places of the records it nests.
    /// </summary>
    public int PlaceCount { get; }

    /// <summary>
    /// The place of the field that <paramref name="path"/> names, relative to the record's first place: a field of the record itself by its position in
    /// declaration order, a field of a record it nests by the nested record's position, then the field's position in that record, and so on.
    /// </summary>
    /// <remarks>
    /// A field of the record itself is at the place of its position. A place does not depend on the pointer width, so a place found when code is compiled
    /// holds when it runs. The offset of a field's bytes can depend on it, when a <c>LongPtr</c> field comes before the field.
    /// </remarks>
    /// <param name="path">The position of the field at each level, the outermost first.</param>
    /// <returns>
    /// The field's place, which <see cref="VBUserDefinedTypeValue.TryReadBytesField"/> and <see cref="VBUserDefinedTypeValue.TryWriteBytesField"/> take;
    /// -1 when the path is empty, a position is out of range, or a field before the last is not a nested record.
    /// </returns>
    public int PlaceOf(ReadOnlySpan<int> path)
    {
        var (shape, first) = (this, 0);
        for (var level = 0; level < path.Length; level++)
        {
            if (path[level] < 0 || path[level] >= shape.Fields.Length)
            {
                return -1;
            }

            var field = shape.Fields[path[level]];
            if (level == path.Length - 1)
            {
                return first + field.Place;
            }

            if (field.Nested is not { } nested)
            {
                return -1;
            }

            (shape, first) = (nested, first + field.NestedPlace);
        }

        return -1;
    }

    /// <summary>
    /// Reads the field at <paramref name="place"/> of a record of this shape from the record's bytes, with no record made of them.
    /// <see cref="VBUserDefinedTypeValue.TryReadBytesField"/> reads a field of a record the same way.
    /// </summary>
    /// <param name="record">The bytes of the record, <see cref="ByteSize"/> of them at least.</param>
    /// <param name="place">The field's place in the record (<see cref="PlaceOf"/>).</param>
    /// <param name="encoding">How the field's value is encoded, which the caller expects.</param>
    /// <param name="integral">The payload of an encoding of an integer, a <c>Boolean</c> or a <c>Currency</c>.</param>
    /// <param name="floating">The payload of an encoding of a <c>Single</c> or a <c>Double</c>.</param>
    /// <returns><see langword="false"/> when there is no field there, or it is not held as bytes encoded as <paramref name="encoding"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="record"/> is too short to hold the field.</exception>
    public bool TryReadBytes(ReadOnlySpan<byte> record, int place, RecordFieldEncoding encoding, out long integral, out double floating)
    {
        if (!IsBytesAt(place, encoding, out var offset))
        {
            (integral, floating) = (0, 0);
            return false;
        }

        BlockBytesCell.Read(record[offset..], encoding, out integral, out floating);
        return true;
    }

    /// <summary>
    /// Writes a payload to the field at <paramref name="place"/> of a record of this shape, in the record's bytes.
    /// </summary>
    /// <remarks>
    /// Only the bytes are written. A caller that writes the bytes of a <see cref="ValueBlock"/> calls <see cref="ValueBlock.Written"/> afterwards, so that the
    /// cells made of its fields read them again. <see cref="VBUserDefinedTypeValue.TryWriteBytesField"/> writes a field of a record and does both.
    /// </remarks>
    /// <param name="record">The bytes of the record, <see cref="ByteSize"/> of them at least.</param>
    /// <param name="place">The field's place in the record (<see cref="PlaceOf"/>).</param>
    /// <param name="encoding">How the field's value is encoded, which the caller expects.</param>
    /// <param name="integral">The payload of an encoding of an integer, a <c>Boolean</c> or a <c>Currency</c>.</param>
    /// <param name="floating">The payload of an encoding of a <c>Single</c> or a <c>Double</c>.</param>
    /// <returns><see langword="false"/> when there is no field there, or it is not held as bytes encoded as <paramref name="encoding"/>: nothing is
    /// written.</returns>
    /// <exception cref="OverflowException"><paramref name="integral"/> is out of the range of <paramref name="encoding"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="record"/> is too short to hold the field.</exception>
    public bool TryWriteBytes(Span<byte> record, int place, RecordFieldEncoding encoding, long integral, double floating)
    {
        if (!IsBytesAt(place, encoding, out var offset))
        {
            return false;
        }

        BlockBytesCell.Write(record[offset..], encoding, integral, floating);
        return true;
    }

    // the offset of the bytes field at place, when it is one encoded as encoding.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal bool IsBytesAt(int place, RecordFieldEncoding encoding, out int offset)
    {
        offset = place >= 0 && place < _bytesAt.Length && encoding != RecordFieldEncoding.None && _bytesAt[place].Encoding == encoding
            ? _bytesAt[place].Offset
            : -1;
        return offset >= 0;
    }

    private static RecordShape Make(VBUserDefinedType type, HashSet<VBUserDefinedType> nesting)
    {
        var declared = type.DeclaredFields;
        var fields = ImmutableArray.CreateBuilder<RecordShapeField>(declared.Length);
        var (bytes, slots, places) = (0, 0, declared.Length);
        foreach (var field in declared)
        {
            var place = fields.Count;
            if (field.ResolvedType is VBUserDefinedType nestedType && !nesting.Contains(nestedType))
            {
                var nested = Shapes.TryGetValue(nestedType.Symbol, out var held) && held.IsShapeOf(nestedType) ? held : Made(nestedType, nesting);
                bytes = nested.ByteSize == 0 ? bytes : Aligned(bytes, 8);
                fields.Add(new RecordShapeField(field, RecordFieldKind.Nested, bytes, slots, place, places, RecordFieldEncoding.None, nested));
                (bytes, slots, places) = (bytes + nested.ByteSize, slots + nested.SlotCount, places + nested.PlaceCount);
            }
            else if (EncodingOf(field) is var encoding and not RecordFieldEncoding.None)
            {
                var width = WidthOf(encoding);
                bytes = Aligned(bytes, width);
                fields.Add(new RecordShapeField(field, RecordFieldKind.Bytes, bytes, -1, place, -1, encoding, null));
                bytes += width;
            }
            else
            {
                fields.Add(new RecordShapeField(field, RecordFieldKind.Reference, -1, slots, place, -1, RecordFieldEncoding.None, null));
                slots++;
            }
        }

        return new RecordShape(type, fields.MoveToImmutable(), bytes, slots, places);
    }

    private static RecordFieldEncoding EncodingOf(VBUserDefinedTypeFieldSymbol field) => EncodingOf(field.ResolvedType);

    // a field, or an element of an array, is held as bytes when its type's default value is a number, a Boolean or a Date, whose runtime value is one the
    // bytes encode.
    internal static RecordFieldEncoding EncodingOf(VBType? type) => type?.DefaultValue switch
    {
        (VBByteValue or VBIntegerValue or VBBooleanValue or VBLongValue or VBLongLongValue or VBLongPtrValue or VBSingleValue or VBDoubleValue
            or VBCurrencyValue or VBDateValue) and var value => EncodingOf(value.RuntimeValue),
        _ => RecordFieldEncoding.None,
    };

    private static RecordFieldEncoding EncodingOf(IRuntimeValue value) => value switch
    {
        VBRuntimeValue<byte> => RecordFieldEncoding.Byte,
        VBRuntimeValue<short> => RecordFieldEncoding.Int16,
        VBRuntimeBooleanValue => RecordFieldEncoding.Boolean,
        VBRuntimeValue<int> => RecordFieldEncoding.Int32,
        VBRuntimeValue<long> => RecordFieldEncoding.Int64,
        VBRuntimeValue<float> => RecordFieldEncoding.Single,
        VBRuntimeValue<double> => RecordFieldEncoding.Double,
        VBRuntimeValue<VBRuntimeCurrencyValue> => RecordFieldEncoding.Currency,
        _ => RecordFieldEncoding.None,
    };

    /// <summary>
    /// How many bytes a field of <paramref name="encoding"/> takes.
    /// </summary>
    /// <param name="encoding">The encoding of a bytes field.</param>
    /// <returns>The field's width in bytes; 0 for <see cref="RecordFieldEncoding.None"/>.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int WidthOf(RecordFieldEncoding encoding) => encoding switch
    {
        RecordFieldEncoding.Byte => 1,
        RecordFieldEncoding.Int16 or RecordFieldEncoding.Boolean => 2,
        RecordFieldEncoding.Int32 or RecordFieldEncoding.Single => 4,
        RecordFieldEncoding.Int64 or RecordFieldEncoding.Double or RecordFieldEncoding.Currency => 8,
        _ => 0,
    };

    private static int Aligned(int offset, int alignment) => alignment <= 1 ? offset : (offset + alignment - 1) / alignment * alignment;
}

/// <summary>
/// Where one field of a record is held in its <see cref="ValueBlock"/>.
/// </summary>
/// <param name="Symbol">The field.</param>
/// <param name="Kind">Whether the field is bytes, a nested record or a reference slot.</param>
/// <param name="Offset">The field's offset in the bytes of the record: a bytes field's, or a nested record's first byte; -1 for a reference slot.</param>
/// <param name="Slot">The field's reference slot, or a nested record's first slot; -1 for a bytes field.</param>
/// <param name="Place">The field's place among what is made of the record's fields on first need, relative to the record's first place.</param>
/// <param name="NestedPlace">A nested record's first place, relative to the record's first place; -1 for any other field.</param>
/// <param name="Encoding">How a bytes field's value is encoded; <see cref="RecordFieldEncoding.None"/> for any other field.</param>
/// <param name="Nested">A nested record's shape; <see langword="null"/> for any other field.</param>
public readonly record struct RecordShapeField(
    VBUserDefinedTypeFieldSymbol Symbol, RecordFieldKind Kind, int Offset, int Slot, int Place, int NestedPlace, RecordFieldEncoding Encoding,
    RecordShape? Nested);

/// <summary>
/// Where a field of a record is held.
/// </summary>
public enum RecordFieldKind
{
    /// <summary>
    /// The field's value is bytes of the record, at the field's offset.
    /// </summary>
    Bytes,

    /// <summary>
    /// The field is a record, inline: its bytes and its slots are the record's own, from the field's offset and slot.
    /// </summary>
    Nested,

    /// <summary>
    /// The field's value is a typed value in a reference slot of the record.
    /// </summary>
    Reference,
}

/// <summary>
/// How the value of a bytes field is encoded, little-endian: the runtime value of a field of its type.
/// </summary>
public enum RecordFieldEncoding
{
    /// <summary>
    /// The field is not a bytes field.
    /// </summary>
    None,

    /// <summary>
    /// A <c>Byte</c>, one byte.
    /// </summary>
    Byte,

    /// <summary>
    /// An <c>Integer</c>, two bytes.
    /// </summary>
    Int16,

    /// <summary>
    /// A <c>Boolean</c>, two bytes, 0 for <c>False</c> and -1 for <c>True</c>.
    /// </summary>
    Boolean,

    /// <summary>
    /// A <c>Long</c>, a 32-bit <c>LongPtr</c> or an <c>Enum</c>, four bytes.
    /// </summary>
    Int32,

    /// <summary>
    /// A <c>LongLong</c> or a 64-bit <c>LongPtr</c>, eight bytes.
    /// </summary>
    Int64,

    /// <summary>
    /// A <c>Single</c>, four bytes.
    /// </summary>
    Single,

    /// <summary>
    /// A <c>Double</c> or a <c>Date</c> (its serial value), eight bytes.
    /// </summary>
    Double,

    /// <summary>
    /// A <c>Currency</c>, eight bytes: its value times 10,000.
    /// </summary>
    Currency,
}
