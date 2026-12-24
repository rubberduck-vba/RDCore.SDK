using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace RDCore.SDK.Runtime.Shared;

/// <summary>
/// A managed method that native code can call by its address, with a signature that is known only when the program runs.
/// </summary>
/// <remarks>
/// <para>
/// <strong>The address is valid for as long as this object is reachable.</strong> Native code holds no reference to it: whoever gives the address away
/// keeps the object until native code no longer has the address. A call to the address of a collected callback ends the process or runs
/// another callback, because the runtime reuses function pointers.
/// </para>
/// <para>
/// No exception leaves the callback: one that did would unwind native frames, which can end the process or leave the native code in a broken state. The
/// handler runs on whichever thread native code calls the address from, and may run on several at once.
/// </para>
/// <para>
/// Arguments and results travel as the platform's default calling convention says: on 32-bit Windows, that is <c>stdcall</c>.
/// </para>
/// </remarks>
public sealed unsafe class NativeCallback
{
    private readonly Handler _handler;
    private readonly Action<Exception> _failed;
    private readonly int _resultSize;

    // the function pointer is freed with the delegate it was made from, and holds no reference to it.
    private readonly Delegate _entry;

    private NativeCallback(Signature signature, Handler handler, Action<Exception> failed)
    {
        _handler = handler;
        _failed = failed;
        _resultSize = signature.ResultSize;
        _entry = signature.Entry.CreateDelegate(signature.DelegateType, this);
        Address = Marshal.GetFunctionPointerForDelegate(_entry);
    }

    /// <summary>
    /// What runs when native code calls the address.
    /// </summary>
    /// <param name="words">The arguments, one word each, in order. An integer or a pointer is widened to 64 bits by its type: a <see cref="byte"/> with
    /// zeros, any other with its sign. A <see cref="float"/> or a <see cref="double"/> is the bits of the <see cref="double"/> it is. A structure
    /// is the address of the callback's own copy, valid until the handler returns.</param>
    /// <param name="result">The address where a returned structure is written, all zeros when the handler starts and valid until it returns; 0 when the
    /// callback returns a number or nothing.</param>
    /// <returns>The result, as a word of the same form as an argument's: the low bytes of an integer, the bits of a <see cref="double"/> for a
    /// <see cref="float"/> or a <see cref="double"/>. Ignored when the callback returns a structure or nothing.</returns>
    public delegate long Handler(ReadOnlySpan<long> words, nint result);

    /// <summary>
    /// The address native code calls: a function pointer of the signature given to <see cref="Create"/>. It doesn't change, and no other reachable
    /// callback has it.
    /// </summary>
    public nint Address { get; }

    /// <summary>
    /// Makes a function pointer of a signature, which runs a handler.
    /// </summary>
    /// <remarks>
    /// The code of a signature is made once in the process and kept: a callback of a signature already seen costs a delegate and its function pointer.
    /// </remarks>
    /// <param name="returns">What native code gets back: <see cref="void"/>, or one of the types <paramref name="takes"/> can hold.</param>
    /// <param name="takes">What native code passes, in order: <see cref="byte"/>, <see cref="short"/>, <see cref="int"/>, <see cref="long"/>,
    /// <see cref="nint"/>, <see cref="float"/>, <see cref="double"/>, or a type <see cref="StructureOf"/> gave.</param>
    /// <param name="handler">What a call runs.</param>
    /// <param name="failed">Gets an exception the handler throws, on the thread of the call and before native code goes on. Native code then gets 0, or a
    /// structure of zeros. An exception this throws is dropped.</param>
    /// <returns>The callback, which the caller keeps for as long as native code has its address.</returns>
    /// <exception cref="ArgumentException"><paramref name="returns"/> or an element of <paramref name="takes"/> is a type a callback can't pass.</exception>
    /// <exception cref="PlatformNotSupportedException">The process can't generate code while it runs (an application compiled ahead of time).</exception>
    public static NativeCallback Create(Type returns, ReadOnlySpan<Type> takes, Handler handler, Action<Exception> failed)
    {
        ArgumentNullException.ThrowIfNull(returns);
        ArgumentNullException.ThrowIfNull(handler);
        ArgumentNullException.ThrowIfNull(failed);
        ThrowUnlessSupported(RuntimeFeature.IsDynamicCodeSupported);
        return new NativeCallback(Emitted.SignatureOf(returns, takes), handler, failed);
    }

    /// <summary>
    /// The type that stands for a structure passed or returned by value, in the signature given to <see cref="Create"/>.
    /// </summary>
    /// <remarks>
    /// It is passed as a C structure of 64-bit integers. On Windows x64 only the size decides how a structure travels, so it stands for any structure of
    /// the size. Elsewhere the fields can decide too, and it can't stand for a structure whose floating-point fields travel in floating-point registers. On
    /// Linux and macOS x64, that can be a structure of up to 16 bytes; on Arm64, one made only of up to four floating-point fields of one type.
    /// </remarks>
    /// <param name="size">The size of the structure in bytes: a positive multiple of 8.</param>
    /// <returns>The type, the same one for every call with the size.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="size"/> is not a positive multiple of 8.</exception>
    /// <exception cref="PlatformNotSupportedException">The process can't generate code while it runs.</exception>
    public static Type StructureOf(int size)
    {
        if (size <= 0 || size % sizeof(long) != 0)
        {
            throw new ArgumentOutOfRangeException(nameof(size), size, "The size of a structure is a positive multiple of 8.");
        }

        ThrowUnlessSupported(RuntimeFeature.IsDynamicCodeSupported);
        return Emitted.StructureOf(size);
    }

    internal static void ThrowUnlessSupported(bool generatesCode)
    {
        if (!generatesCode)
        {
            throw new PlatformNotSupportedException("A native callback needs a process that can generate code while it runs.");
        }
    }

    // what the emitted entry calls, with the arguments as words: the one place where the handler runs, and nothing it throws goes further.
    private long Enter(long* words, int count, nint result)
    {
        try
        {
            return _handler(new ReadOnlySpan<long>(words, count), result);
        }
        catch (Exception exception)
        {
            // the handler may have written a part of the structure.
            new Span<byte>((void*)result, _resultSize).Clear();
            try
            {
                _failed(exception);
            }
            catch (Exception)
            {
                // native code is the only caller left to tell, and it can't be told.
            }

            return 0;
        }
    }

    // the code of a signature: the delegate type the function pointer is made for, and the method behind it, whose first parameter is the callback.
    private sealed record Signature(Type DelegateType, DynamicMethod Entry, int ResultSize);

    // what is generated, kept for the life of the process. Its fields are made at the first use, after the check that the process can generate code.
    private static class Emitted
    {
        private static readonly Lock Gate = new();

        private static readonly ModuleBuilder Module = AssemblyBuilder
            .DefineDynamicAssembly(new AssemblyName("RDCore.SDK.NativeCallbacks"), AssemblyBuilderAccess.Run)
            .DefineDynamicModule("RDCore.SDK.NativeCallbacks");

        private static readonly Dictionary<int, Type> Structures = [];
        private static readonly Dictionary<Type, int> StructureSizes = [];

        // by the names of the types, the result's first: no two types a signature can hold have the same name.
        private static readonly Dictionary<string, Signature> Signatures = [];

        private static readonly MethodInfo EnterMethod = typeof(NativeCallback).GetMethod(nameof(Enter), BindingFlags.Instance | BindingFlags.NonPublic)!;
        private static readonly MethodInfo BitsOfDouble = typeof(BitConverter).GetMethod(nameof(BitConverter.DoubleToInt64Bits))!;
        private static readonly MethodInfo DoubleOfBits = typeof(BitConverter).GetMethod(nameof(BitConverter.Int64BitsToDouble))!;

        public static Type StructureOf(int size)
        {
            lock (Gate)
            {
                if (!Structures.TryGetValue(size, out var type))
                {
                    // a field for each word, not one field and a size: how a structure travels depends on its fields.
                    var builder = Module.DefineType($"Structure{size}", TypeAttributes.Public | TypeAttributes.Sealed | TypeAttributes.SequentialLayout,
                        typeof(ValueType));
                    for (var index = 0; index < size / sizeof(long); index++)
                    {
                        builder.DefineField($"Word{index}", typeof(long), FieldAttributes.Public);
                    }

                    type = builder.CreateType();
                    Structures.Add(size, type);
                    StructureSizes.Add(type, size);
                }

                return type;
            }
        }

        public static Signature SignatureOf(Type returns, ReadOnlySpan<Type> takes)
        {
            lock (Gate)
            {
                if (returns != typeof(void) && !IsPassed(returns))
                {
                    throw new ArgumentException($"A native callback can't return a {returns}.", nameof(returns));
                }

                var names = new string[takes.Length + 1];
                names[0] = returns.Name;
                for (var index = 0; index < takes.Length; index++)
                {
                    if (!IsPassed(takes[index]))
                    {
                        throw new ArgumentException($"A native callback can't take a {takes[index]} (argument {index + 1}).", nameof(takes));
                    }

                    names[index + 1] = takes[index].Name;
                }

                var key = string.Join(',', names);
                if (!Signatures.TryGetValue(key, out var signature))
                {
                    var types = takes.ToArray();
                    signature = new Signature(DefineDelegate($"Callback{Signatures.Count}", returns, types), EmitEntry(returns, types),
                        StructureSizes.GetValueOrDefault(returns));
                    Signatures.Add(key, signature);
                }

                return signature;
            }
        }

        private static bool IsPassed(Type? type)
            => type is not null
                && (type == typeof(byte) || type == typeof(short) || type == typeof(int) || type == typeof(long) || type == typeof(nint)
                    || IsFloatingPoint(type) || StructureSizes.ContainsKey(type));

        private static bool IsFloatingPoint(Type type) => type == typeof(float) || type == typeof(double);

        // a delegate type of its own for each signature: a function pointer can't be made for a generic one. Without an attribute, it is called in the
        // platform's default convention.
        private static Type DefineDelegate(string name, Type returns, Type[] takes)
        {
            var builder = Module.DefineType(name, TypeAttributes.Public | TypeAttributes.Sealed, typeof(MulticastDelegate));
            builder.DefineConstructor(MethodAttributes.Public | MethodAttributes.HideBySig | MethodAttributes.RTSpecialName, CallingConventions.Standard,
                [typeof(object), typeof(nint)]).SetImplementationFlags(MethodImplAttributes.Runtime | MethodImplAttributes.Managed);
            builder.DefineMethod("Invoke", MethodAttributes.Public | MethodAttributes.HideBySig | MethodAttributes.NewSlot | MethodAttributes.Virtual,
                returns, takes).SetImplementationFlags(MethodImplAttributes.Runtime | MethodImplAttributes.Managed);
            return builder.CreateType();
        }

        // (NativeCallback callback, the arguments): each argument stored as a word in a block of the stack, Enter called with it, and its word returned as
        // the type native code expects.
        private static DynamicMethod EmitEntry(Type returns, Type[] takes)
        {
            Type[] parameters = [typeof(NativeCallback), .. takes];
            var method = new DynamicMethod("RDCore.NativeCallback", returns, parameters, typeof(NativeCallback), skipVisibility: true);
            var il = method.GetILGenerator();

            var words = il.DeclareLocal(typeof(long*));
            if (takes.Length > 0)
            {
                il.Emit(OpCodes.Ldc_I4, takes.Length * sizeof(long));
                il.Emit(OpCodes.Conv_U);
                il.Emit(OpCodes.Localloc);
                il.Emit(OpCodes.Stloc, words);
            }

            for (var index = 0; index < takes.Length; index++)
            {
                il.Emit(OpCodes.Ldloc, words);
                il.Emit(OpCodes.Ldc_I4, index * sizeof(long));
                il.Emit(OpCodes.Add);
                EmitWordOf(il, takes[index], (short)(index + 1));
                il.Emit(OpCodes.Stind_I8);
            }

            // the locals of a method start as zeros, the structure to return included.
            var structure = StructureSizes.ContainsKey(returns) ? il.DeclareLocal(returns) : null;

            il.Emit(OpCodes.Ldarg_0);
            il.Emit(OpCodes.Ldloc, words);
            il.Emit(OpCodes.Ldc_I4, takes.Length);
            if (structure is null)
            {
                il.Emit(OpCodes.Ldc_I4_0);
            }
            else
            {
                il.Emit(OpCodes.Ldloca, structure);
            }

            il.Emit(OpCodes.Conv_U);
            il.Emit(OpCodes.Call, EnterMethod);

            if (structure is not null)
            {
                il.Emit(OpCodes.Pop);
                il.Emit(OpCodes.Ldloc, structure);
            }
            else
            {
                EmitResult(il, returns);
            }

            il.Emit(OpCodes.Ret);
            return method;
        }

        private static void EmitWordOf(ILGenerator il, Type type, short argument)
        {
            if (StructureSizes.ContainsKey(type))
            {
                il.Emit(OpCodes.Ldarga, argument);
                il.Emit(OpCodes.Conv_I8);
                return;
            }

            il.Emit(OpCodes.Ldarg, argument);
            if (IsFloatingPoint(type))
            {
                il.Emit(OpCodes.Conv_R8);
                il.Emit(OpCodes.Call, BitsOfDouble);
            }
            else
            {
                il.Emit(type == typeof(byte) ? OpCodes.Conv_U8 : OpCodes.Conv_I8);
            }
        }

        // the word on the stack, as a number of the type; nothing for a method that returns nothing.
        private static void EmitResult(ILGenerator il, Type type)
        {
            if (type == typeof(void))
            {
                il.Emit(OpCodes.Pop);
            }
            else if (IsFloatingPoint(type))
            {
                il.Emit(OpCodes.Call, DoubleOfBits);
                il.Emit(type == typeof(float) ? OpCodes.Conv_R4 : OpCodes.Conv_R8);
            }
            else
            {
                il.Emit(type == typeof(byte) ? OpCodes.Conv_U1
                    : type == typeof(short) ? OpCodes.Conv_I2
                    : type == typeof(int) ? OpCodes.Conv_I4
                    : type == typeof(nint) ? OpCodes.Conv_I
                    : OpCodes.Conv_I8);
            }
        }
    }
}
