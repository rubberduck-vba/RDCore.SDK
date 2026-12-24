using RDCore.SDK.Runtime.Shared;
using System.Runtime.CompilerServices;

namespace RDCore.Tests.Runtime;

/// <summary>
/// A native callback is called through a function pointer of its signature, as native code calls it: its handler gets each argument as a word, its result
/// comes back as the type the signature says, and an exception stays on the managed side.
/// </summary>
[TestClass]
public sealed unsafe class NativeCallbackTests
{
    private readonly List<NativeCallback> _callbacks = [];
    private readonly List<Exception> _failures = [];

    // a callback is valid while it is reachable: the test's are, until it has ended.
    [TestCleanup]
    public void KeepTheCallbacksUntilHere() => GC.KeepAlive(_callbacks);

    [TestMethod]
    public void AnInteger_IsAWord_WidenedByItsType()
    {
        long[] seen = [];
        var address = AddressOf(typeof(long), [typeof(byte), typeof(short), typeof(int), typeof(long), typeof(nint)], (words, _) =>
        {
            seen = words.ToArray();
            return long.MinValue + 1;
        });

        var result = ((delegate* unmanaged[Stdcall]<byte, short, int, long, nint, long>)address)(200, -2, -3, long.MinValue, -5);

        CollectionAssert.AreEqual(new long[] { 200, -2, -3, long.MinValue, -5 }, seen);
        Assert.AreEqual(long.MinValue + 1, result);
    }

    [TestMethod]
    public void ASmallInteger_IsReadFromItsOwnBytes_WhateverIsAboveThem()
    {
        // Apple's Arm64 convention has the caller extend a small integer; the others leave the bytes above it undefined. In a 32-bit process, a long
        // takes two places on the stack, so it can't stand for a word of one.
        if (OperatingSystem.IsMacOS() || !Environment.Is64BitProcess)
        {
            return;
        }

        long[] seen = [];
        var address = AddressOf(typeof(long), [typeof(short), typeof(byte), typeof(int)], (words, _) =>
        {
            seen = words.ToArray();
            return 0;
        });

        ((delegate* unmanaged[Stdcall]<long, long, long, long>)address)(0x7777_7777_7777_FFFE, 0x7777_7777_7777_77C8, 0x7777_7777_FFFF_FFFD);

        CollectionAssert.AreEqual(new long[] { -2, 200, -3 }, seen);
    }

    [TestMethod]
    public void AnIntegerResult_IsTheLowBytesOfTheWord()
    {
        const long word = 0x0123_4567_89AB_CDEF;

        Assert.AreEqual((byte)0xEF, ((delegate* unmanaged[Stdcall]<byte>)AddressOf(typeof(byte), [], (_, _) => word))());
        Assert.AreEqual(unchecked((short)0xCDEF), ((delegate* unmanaged[Stdcall]<short>)AddressOf(typeof(short), [], (_, _) => word))());
        Assert.AreEqual(unchecked((int)0x89AB_CDEF), ((delegate* unmanaged[Stdcall]<int>)AddressOf(typeof(int), [], (_, _) => word))());
        Assert.AreEqual(unchecked((nint)word), ((delegate* unmanaged[Stdcall]<nint>)AddressOf(typeof(nint), [], (_, _) => word))());
        Assert.AreEqual(-7, ((delegate* unmanaged[Stdcall]<int>)AddressOf(typeof(int), [], (_, _) => -7))());
    }

    [TestMethod]
    public void AFloatingPointResult_IsTheBitsOfADouble()
    {
        var single = AddressOf(typeof(float), [], (_, _) => BitConverter.DoubleToInt64Bits(-1.5));
        var wide = AddressOf(typeof(double), [], (_, _) => BitConverter.DoubleToInt64Bits(0.1));

        Assert.AreEqual(-1.5f, ((delegate* unmanaged[Stdcall]<float>)single)());
        Assert.AreEqual(0.1, ((delegate* unmanaged[Stdcall]<double>)wide)());
    }

    [TestMethod]
    public void ACallbackThatReturnsNothing_RunsItsHandler()
    {
        long[] seen = [];
        nint place = -1;
        var address = AddressOf(typeof(void), [typeof(int)], (words, result) =>
        {
            seen = words.ToArray();
            place = result;
            return 5;
        });

        ((delegate* unmanaged[Stdcall]<int, void>)address)(-9);

        CollectionAssert.AreEqual(new long[] { -9 }, seen);
        Assert.AreEqual((nint)0, place, "there is no structure to write");
    }

    // ten integers and ten floating-point numbers: more of each than any of the calling conventions passes in registers, so some of both are on the stack.
    [TestMethod]
    public void IntegersAndFloatingPointNumbers_KeepTheirOrder_InRegistersAndOnTheStack()
    {
        long[] seen = [];
        Type[] takes =
        [
            typeof(int), typeof(double), typeof(short), typeof(float), typeof(long), typeof(double), typeof(byte), typeof(float), typeof(nint), typeof(double),
            typeof(int), typeof(float), typeof(short), typeof(double), typeof(byte), typeof(float), typeof(short), typeof(float), typeof(int), typeof(double),
        ];
        var address = AddressOf(typeof(double), takes, (words, _) =>
        {
            seen = words.ToArray();
            return BitConverter.DoubleToInt64Bits(20.25);
        });

        var result = ((delegate* unmanaged[Stdcall]<int, double, short, float, long, double, byte, float, nint, double,
            int, float, short, double, byte, float, short, float, int, double, double>)address)(
            -1, 2.5, -3, -4.5f, -5, 6.5, 7, 8.5f, -9, -10.5, -11, 12.5f, -13, 14.5, 215, -16.5f, -17, 18.5f, -19, -20.5);

        long[] expected =
        [
            -1, Bits(2.5), -3, Bits(-4.5), -5, Bits(6.5), 7, Bits(8.5), -9, Bits(-10.5),
            -11, Bits(12.5), -13, Bits(14.5), 215, Bits(-16.5), -17, Bits(18.5), -19, Bits(-20.5),
        ];
        CollectionAssert.AreEqual(expected, seen);
        Assert.AreEqual(20.25, result);
    }

    [TestMethod]
    public void AStructureByValue_IsTheAddressOfACopy_WhereverItIsAmongTheArguments()
    {
        long[] seen = [];
        Type[] takes =
        [
            NativeCallback.StructureOf(24), typeof(double), NativeCallback.StructureOf(16), typeof(int), NativeCallback.StructureOf(8),
            NativeCallback.StructureOf(16), NativeCallback.StructureOf(24),
        ];
        var address = AddressOf(typeof(int), takes, (words, _) =>
        {
            seen =
            [
                .. new ReadOnlySpan<long>((void*)words[0], 3), words[1], .. new ReadOnlySpan<long>((void*)words[2], 2), words[3],
                .. new ReadOnlySpan<long>((void*)words[4], 1), .. new ReadOnlySpan<long>((void*)words[5], 2), .. new ReadOnlySpan<long>((void*)words[6], 3),
            ];
            *(long*)words[0] = 99;
            return 1;
        });
        var first = new Words3(1, 2, 3);

        var result = ((delegate* unmanaged[Stdcall]<Words3, double, Words2, int, Words1, Words2, Words3, int>)address)(
            first, 4.5, new Words2(5, 6), -7, new Words1(8), new Words2(9, 10), new Words3(11, 12, 13));

        CollectionAssert.AreEqual(new long[] { 1, 2, 3, Bits(4.5), 5, 6, -7, 8, 9, 10, 11, 12, 13 }, seen);
        Assert.AreEqual(1, result);
        Assert.AreEqual(new Words3(1, 2, 3), first, "a write to the copy doesn't reach the caller's");
    }

    [TestMethod]
    public void AStructureReturned_IsWhatTheHandlerWrote_AndZerosWhereItDidNot()
    {
        Type[] takes = [typeof(int), typeof(double)];
        NativeCallback.Handler writeTheFirstWord = (words, result) =>
        {
            *(long*)result = words[0];
            return 77;
        };
        NativeCallback.Handler writeTheLastWordOfThree = (words, result) =>
        {
            ((long*)result)[2] = words[1];
            return 77;
        };

        var one = AddressOf(NativeCallback.StructureOf(8), takes, writeTheFirstWord);
        var two = AddressOf(NativeCallback.StructureOf(16), takes, writeTheFirstWord);
        var three = AddressOf(NativeCallback.StructureOf(24), takes, writeTheLastWordOfThree);

        Assert.AreEqual(new Words1(-4), ((delegate* unmanaged[Stdcall]<int, double, Words1>)one)(-4, 5.5));
        Assert.AreEqual(new Words2(-4, 0), ((delegate* unmanaged[Stdcall]<int, double, Words2>)two)(-4, 5.5));
        Assert.AreEqual(new Words3(0, 0, Bits(5.5)), ((delegate* unmanaged[Stdcall]<int, double, Words3>)three)(-4, 5.5));
    }

    [TestMethod]
    public void AnExceptionOfTheHandler_GoesToFailed_AndNativeCodeGetsZero()
    {
        var thrown = new InvalidOperationException();
        var number = AddressOf(typeof(int), [typeof(int)], (_, _) => throw thrown);
        var structure = AddressOf(NativeCallback.StructureOf(24), [], (_, result) =>
        {
            *(Words3*)result = new Words3(1, 2, 3);
            throw thrown;
        });

        Assert.AreEqual(0, ((delegate* unmanaged[Stdcall]<int, int>)number)(1));
        Assert.AreEqual(default(Words3), ((delegate* unmanaged[Stdcall]<Words3>)structure)(), "nothing of what it had written");

        CollectionAssert.AreEqual(new Exception[] { thrown, thrown }, _failures);
    }

    [TestMethod]
    public void AnExceptionOfFailed_IsDropped()
    {
        var calls = 0;
        var callback = NativeCallback.Create(typeof(int), [], (_, _) => throw new InvalidOperationException(), _ =>
        {
            calls++;
            throw new InvalidOperationException();
        });
        _callbacks.Add(callback);

        Assert.AreEqual(0, ((delegate* unmanaged[Stdcall]<int>)callback.Address)());
        Assert.AreEqual(1, calls);
    }

    [TestMethod]
    public void TwoCallbacksOfOneSignature_EachRunTheirOwnHandler()
    {
        var doubles = AddressOf(typeof(int), [typeof(int)], (words, _) => words[0] * 2);
        var negates = AddressOf(typeof(int), [typeof(int)], (words, _) => -words[0]);

        Assert.AreEqual(42, ((delegate* unmanaged[Stdcall]<int, int>)doubles)(21));
        Assert.AreEqual(-21, ((delegate* unmanaged[Stdcall]<int, int>)negates)(21));
    }

    [TestMethod]
    public void ACallbackThatIsKept_IsCalledAfterACollection()
    {
        // made in a method of its own, so that nothing but the callback refers to what it holds.
        var address = Make();

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        Assert.AreEqual(8, ((delegate* unmanaged[Stdcall]<int, int>)address)(7));

        [MethodImpl(MethodImplOptions.NoInlining)]
        nint Make() => AddressOf(typeof(int), [typeof(int)], (words, _) => words[0] + 1);
    }

    [TestMethod]
    [DataRow(typeof(string))]
    [DataRow(typeof(decimal))]
    [DataRow(typeof(ushort))]
    [DataRow(typeof(Words3))]
    public void ATypeACallbackCannotPass_IsRefusedWhenItIsMade(Type type)
    {
        Assert.AreEqual("returns", Assert.ThrowsExactly<ArgumentException>(() => AddressOf(type, [], (_, _) => 0)).ParamName);
        Assert.AreEqual("takes", Assert.ThrowsExactly<ArgumentException>(() => AddressOf(typeof(int), [typeof(int), type], (_, _) => 0)).ParamName);
    }

    [TestMethod]
    public void AnArgumentOfNoType_IsRefusedWhenItIsMade()
        => Assert.AreEqual("takes", Assert.ThrowsExactly<ArgumentException>(() => AddressOf(typeof(int), [typeof(void)], (_, _) => 0)).ParamName);

    [TestMethod]
    [DataRow(0)]
    [DataRow(-8)]
    [DataRow(12)]
    public void AStructureOfNoWholeWords_IsRefused(int size)
        => Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => NativeCallback.StructureOf(size));

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AProcessThatCannotGenerateCode_IsRefused(bool generatesCode)
    {
        if (generatesCode)
        {
            NativeCallback.ThrowUnlessSupported(generatesCode);
        }
        else
        {
            Assert.ThrowsExactly<PlatformNotSupportedException>(() => NativeCallback.ThrowUnlessSupported(generatesCode));
        }
    }

    private nint AddressOf(Type returns, Type[] takes, NativeCallback.Handler handler)
    {
        var callback = NativeCallback.Create(returns, takes, handler, _failures.Add);
        _callbacks.Add(callback);
        return callback.Address;
    }

    private static long Bits(double value) => BitConverter.DoubleToInt64Bits(value);

    private readonly record struct Words1(long First);

    private readonly record struct Words2(long First, long Second);

    private readonly record struct Words3(long First, long Second, long Third);
}
