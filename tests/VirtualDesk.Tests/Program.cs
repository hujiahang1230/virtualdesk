using VirtualDesk.App;

namespace VirtualDesk.Tests;

/// <summary>
/// AccessUnitBuffer 单元测试(无第三方测试框架,`dotnet run` 即可)。
/// 重点覆盖:3/4 字节起始码边界、半截起始码跨块、多帧同块、大帧扩容与环形压缩。
/// </summary>
internal static class Program
{
    private static int _passed;
    private static int _failed;

    private static int Main()
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        Console.WriteLine("AccessUnitBuffer 单元测试");
        Console.WriteLine("==========================");

        Run("01 三字节起始码:拼满下一帧才切出上一帧", Test_BasicThreeByteStartCode);
        Run("02 四字节起始码:前面的 0 归新单元,旧单元不丢尾", Test_FourByteStartCode);
        Run("03 只有一帧时不切出、字节保留", Test_IncompleteKeepsBytes);
        Run("04 起始码被拆到两次 Append 之间", Test_StartCodeSplitAcrossAppend);
        Run("05 一次 Append 多帧,逐帧切出", Test_MultipleFramesPerAppend);
        Run("06 非 AUD 的 NAL 起始码不当边界", Test_IgnoresNonAudNalTypes);
        Run("07 SPS/PPS/IDR 多 NAL 帧原样保留", Test_TypicalStreamShape);
        Run("08 大帧触发扩容,内容逐字节一致", Test_LargeFramesForceGrowth);
        Run("09 环形缓冲压缩后下标正确(容量很小)", Test_CompactionWithTinyCapacity);
        Run("10 空输入与单字节追加", Test_EmptyAndByteByByte);
        Run("11 四字节边界拆分到多次 Append", Test_FourByteBoundarySplitChunks);
        Run("12 每个帧的原始字节必须完整保留(随机四帧)", Test_RandomFramesExactBytes);

        Console.WriteLine();
        Console.WriteLine($"通过 {_passed} / {_passed + _failed}");
        return _failed == 0 ? 0 : 1;
    }

    // ------------------------------------------------------------ 构造测试数据

    /// <summary>3 字节起始码的 AUD 单元(AUD NAL: 09 F0)</summary>
    private static byte[] Aud3(params byte[] payload)
    {
        var list = new List<byte> { 0, 0, 1, 9, 0xF0 };
        list.AddRange(payload);
        return list.ToArray();
    }

    /// <summary>4 字节起始码的 AUD 单元</summary>
    private static byte[] Aud4(params byte[] payload)
    {
        var list = new List<byte> { 0, 0, 0, 1, 9, 0xF0 };
        list.AddRange(payload);
        return list.ToArray();
    }

    private static byte[] Cat(params byte[][] parts)
    {
        var list = new List<byte>();
        foreach (var p in parts) list.AddRange(p);
        return list.ToArray();
    }

    private static byte[] Slice(byte[] src, int start, int end)
    {
        var r = new byte[end - start];
        Array.Copy(src, start, r, 0, r.Length);
        return r;
    }

    // ------------------------------------------------------------ 用例

    private static void Test_BasicThreeByteStartCode()
    {
        var buf = new AccessUnitBuffer();
        var f1 = Aud3(0x41, 0x42, 0x43);
        var f2 = Aud3(0x44, 0x45);
        var f3 = Aud3(0x46);

        buf.Append(f1);
        True(!buf.TryTake(out _), "只有第一帧时不应切出任何单元");
        True(buf.Count == f1.Length, "未切出时缓冲字节数不变");

        buf.Append(f2);
        True(buf.TryTake(out var a1), "拿到下一帧的 AUD 后应能切出第一帧");
        BytesEqual(f1, a1, "第一帧内容应原样");
        True(!buf.TryTake(out _), "第二帧还没等到下一个 AUD");

        buf.Append(f3);
        True(buf.TryTake(out var a2), "应切出第二帧");
        BytesEqual(f2, a2, "第二帧内容应原样");
        True(!buf.TryTake(out _), "只剩第三帧,还不能切出");
    }

    private static void Test_FourByteStartCode()
    {
        var buf = new AccessUnitBuffer();
        var f1 = Aud4(0x41, 0x42);
        var f2 = Aud4(0x43, 0x44, 0x45);

        buf.Append(Cat(f1, f2));
        True(buf.TryTake(out var a1), "应切出第一帧");
        BytesEqual(f1, a1, "四字节起始码的帧不能丢第一个字节");
        True(a1[0] == 0 && a1[1] == 0 && a1[2] == 0 && a1[3] == 1, "仍然是完整的 00 00 00 01");
        True(!buf.TryTake(out _), "第二帧还没有后续 AUD");
    }

    private static void Test_IncompleteKeepsBytes()
    {
        var buf = new AccessUnitBuffer();
        var f1 = Aud3(1, 2, 3, 4, 5, 6);
        buf.Append(f1);
        True(!buf.TryTake(out _), "没有下一帧不应切出");
        True(buf.Count == f1.Length, "未切出时字节必须原样保留");
    }

    private static void Test_StartCodeSplitAcrossAppend()
    {
        var buf = new AccessUnitBuffer();
        var f1 = Aud3(0x11, 0x22);
        var f2 = Aud3(0x33, 0x44);
        var split = f1.Length + 2; // 下一帧起始码的前 2 字节

        buf.Append(Slice(Cat(f1, f2), 0, split));
        True(!buf.TryTake(out _), "半截起始码不能当边界");

        buf.Append(Slice(Cat(f1, f2), split, Cat(f1, f2).Length));
        True(buf.TryTake(out var a1), "补全后应切出第一帧");
        BytesEqual(f1, a1, "第一帧内容应原样");
    }

    private static void Test_MultipleFramesPerAppend()
    {
        var buf = new AccessUnitBuffer();
        var f1 = Aud3(1);
        var f2 = Aud3(2);
        var f3 = Aud3(3);
        var f4 = Aud3(4, 4);

        buf.Append(Cat(f1, f2, f3));
        True(buf.TryTake(out var a1), "应切出 f1");
        BytesEqual(f1, a1, "f1");
        True(buf.TryTake(out var a2), "应切出 f2");
        BytesEqual(f2, a2, "f2");
        True(!buf.TryTake(out _), "f3 还没等到下一个 AUD,不能切出");

        buf.Append(f4);
        True(buf.TryTake(out var a4), "追加 f4 后应切出 f3");
        BytesEqual(f3, a4, "f3 内容");
    }

    private static void Test_IgnoresNonAudNalTypes()
    {
        // 帧内部本身就有大量 00 00 01 起始码(SEI、IDR 片等),它们不能当帧边界
        var f1 = Aud3(0x00, 0x00, 0x01, 0x06, 0x05, 0x01, 0x00, 0x00, 0x01, 0x65, 0x88, 0x84);
        var f2 = Aud3(0xAA);
        var buf = new AccessUnitBuffer();

        buf.Append(Cat(f1, f2));
        True(buf.TryTake(out var a1), "应切出 f1");
        BytesEqual(f1, a1, "帧内非 AUD 的起始码不应被切开");
    }

    private static void Test_TypicalStreamShape()
    {
        var sps = new byte[] { 0, 0, 1, 0x67, 0x64, 0x00, 0x1F };
        var pps = new byte[] { 0, 0, 1, 0x68, 0xEE, 0x3C, 0x80 };
        var idr = new byte[] { 0, 0, 1, 0x65, 0x88, 0x84, 0x00, 0x01 };
        var f1 = Cat(Aud3(), sps, pps, idr);
        var f2 = Aud3(0x99);
        var buf = new AccessUnitBuffer();

        buf.Append(Cat(f1, f2));
        True(buf.TryTake(out var a1), "应切出 f1");
        BytesEqual(f1, a1, "SPS/PPS/IDR 必须原样保留");
    }

    private static void Test_LargeFramesForceGrowth()
    {
        // 初始容量给很小,强制扩容多次
        var buf = new AccessUnitBuffer(64);
        var frames = new List<byte[]>();

        for (var n = 0; n < 12; n += 1)
        {
            var payload = new byte[40000];
            for (var i = 0; i < payload.Length; i += 1) payload[i] = (byte)(0x20 + ((i + n) % 90));
            frames.Add(Aud3(payload));
        }

        // 一次性灌入 11 帧(远超初始容量)
        var all = new List<byte>();
        for (var i = 0; i < 11; i += 1) all.AddRange(frames[i]);
        buf.Append(all.ToArray());

        for (var i = 0; i < 10; i += 1)
        {
            True(buf.TryTake(out var a), $"应切出第 {i + 1} 帧");
            BytesEqual(frames[i], a, $"第 {i + 1} 帧内容");
        }
        True(!buf.TryTake(out _), "第 11 帧还没等到 AUD");

        buf.Append(frames[11]);
        True(buf.TryTake(out var last), "应切出第 11 帧");
        BytesEqual(frames[10], last, "第 11 帧内容");
    }

    private static void Test_CompactionWithTinyCapacity()
    {
        var buf = new AccessUnitBuffer(32);
        var f1 = Aud3(0x31, 0x32);
        var f2 = Aud3(0x33, 0x34, 0x35);
        var f3 = Aud3(0x36);

        buf.Append(Cat(f1, f2));
        True(buf.TryTake(out var a1), "切出 f1");
        BytesEqual(f1, a1, "f1");
        True(buf.Count == f2.Length, "剩余应为 f2 的长度");

        // 追加 f3:数据会移到缓冲区头部(压缩)才能放下
        buf.Append(f3);
        True(buf.TryTake(out var a2), "切出 f2");
        BytesEqual(f2, a2, "f2 在压缩后不能错位");
        True(!buf.TryTake(out _), "f3 还不能切出");
        True(buf.Count == f3.Length, "剩余字节数应为 f3 长度");
    }

    private static void Test_EmptyAndByteByByte()
    {
        var buf = new AccessUnitBuffer(8);
        buf.Append(ReadOnlySpan<byte>.Empty);
        True(buf.Count == 0 && !buf.TryTake(out _), "空输入");

        var f1 = Aud3(0x51);
        var f2 = Aud3(0x52);
        var all = Cat(f1, f2);
        foreach (var b in all) buf.Append(new[] { b });
        True(buf.TryTake(out var a1), "逐字节追加后仍能切帧");
        BytesEqual(f1, a1, "f1");
    }

    private static void Test_FourByteBoundarySplitChunks()
    {
        var buf = new AccessUnitBuffer(16);
        var f1 = Aud3(0x61, 0x62);
        var f2 = Aud4(0x63);
        var all = Cat(f1, f2);

        // 把第二帧的 00 00 00 01 09 拆成 1+1+1+1+1 五段追加
        buf.Append(Slice(all, 0, f1.Length + 1));
        True(!buf.TryTake(out _), "还没凑出完整起始码");
        for (var k = 1; k < 4; k += 1)
        {
            buf.Append(Slice(all, f1.Length + k, f1.Length + k + 1));
            True(!buf.TryTake(out _), $"只到第 {k + 1} 个字节,不应切出");
        }
        // 第 5 个字节是 AUD 的 NAL 类型 09,这时才算完整的 4 字节边界
        buf.Append(Slice(all, f1.Length + 4, f1.Length + 5));
        True(buf.TryTake(out var a1), "起始码齐了应切出 f1");
        BytesEqual(f1, a1, "f1 内容");
    }

    private static void Test_RandomFramesExactBytes()
    {
        var rng = new Random(20261228);
        var buf = new AccessUnitBuffer(256);
        var frames = new List<byte[]>();
        var joined = new List<byte>();

        for (var n = 0; n < 4; n += 1)
        {
            var payload = new byte[500 + rng.Next(5000)];
            rng.NextBytes(payload);
            // 随机数据里可能意外出现 00 00 01 —— 那是合法的 NAL 仿真;改成避免误判
            for (var i = 0; i < payload.Length - 2; i += 1)
            {
                if (payload[i] == 0 && payload[i + 1] == 0 && payload[i + 2] == 1) payload[i + 2] = 2;
            }
            frames.Add(Aud3(payload));
            joined.AddRange(frames[^1]);
        }

        buf.Append(joined.ToArray());
        for (var i = 0; i < 3; i += 1)
        {
            True(buf.TryTake(out var a), $"应切出第 {i + 1} 帧");
            BytesEqual(frames[i], a, $"第 {i + 1} 帧逐字节一致");
        }
        True(!buf.TryTake(out _), "最后一帧没有边界");
    }

    // ------------------------------------------------------------ 迷你断言框架

    private static void Run(string name, Action test)
    {
        try
        {
            test();
            _passed += 1;
            Console.WriteLine("  ✅ " + name);
        }
        catch (Exception ex)
        {
            _failed += 1;
            Console.WriteLine("  ❌ " + name);
            Console.WriteLine("     " + ex.Message);
        }
    }

    private static void True(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    private static void BytesEqual(byte[] expected, byte[] actual, string what)
    {
        if (expected.Length != actual.Length)
            throw new Exception($"{what}: 长度不符,期望 {expected.Length},实际 {actual.Length}");
        for (var i = 0; i < expected.Length; i += 1)
        {
            if (expected[i] != actual[i])
                throw new Exception($"{what}: 第 {i} 字节不符,期望 0x{expected[i]:X2},实际 0x{actual[i]:X2}");
        }
    }
}
