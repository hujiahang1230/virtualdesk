namespace VirtualDesk.App;

/// <summary>
/// 把连续字节流按起始码/AUD 切成 H.264 访问单元(协议 VDS2 的帧边界)。
///
/// 约定:每个访问单元以 AUD(NAL type 9)开头 —— 找到**下一个** AUD 的起始码时,
/// 它之前的部分就是一个完整单元。
///
/// 起始码可能是 3 字节(00 00 01)或 4 字节(00 00 00 01)。4 字节起始码前面那个 0
/// 属于新单元,所以边界要往前吃一格,否则新单元会丢掉起始码的第一个字节。
///
/// 为什么不用 List&lt;byte&gt;:旧实现每读一块都逐字节 Add、每切一帧 RemoveRange(0,N),
/// 大帧和高帧率下会产生大量搬移。这里用可增长的环形(循环)缓冲 + 增量扫描:
///   - 只在新数据到达后从上次扫描位置继续找;
///   - 取出时直接拷贝,未取走的部分不动;
///   - 尾部空间不够时先压缩,再不够才扩容。
///
/// 本类是纯函数式的数据容器,不依赖 Windows API,便于单元测试(见 tests/VirtualDesk.Tests)。
/// </summary>
internal sealed class AccessUnitBuffer
{
    private byte[] _buffer;
    private int _start;   // 有效数据起点
    private int _end;     // 有效数据终点(不含)
    private int _scan;    // 下一次扫描的起点下标(相对于 _buffer)

    public AccessUnitBuffer(int initialCapacity = 256 * 1024)
    {
        _buffer = new byte[Math.Max(64, initialCapacity)];
    }

    /// <summary>当前缓冲中尚未取走的字节数</summary>
    public int Count => _end - _start;

    /// <summary>追加一段字节(通常来自 ffmpeg stdout 的一次 Read)</summary>
    public void Append(ReadOnlySpan<byte> data)
    {
        if (data.Length == 0) return;

        // 先腾尾部空间:不够则压缩(把有效数据挪到 0),再不够才扩容
        if (_buffer.Length - _end < data.Length)
        {
            Compact();
            if (_buffer.Length - _end < data.Length)
            {
                var validCount = Count;
                var needed = validCount + data.Length;
                var capacity = _buffer.Length;
                while (capacity < needed) capacity *= 2;
                var enlarged = new byte[capacity];
                Buffer.BlockCopy(_buffer, _start, enlarged, 0, validCount);
                _scan -= _start;
                _start = 0;
                _end = validCount;
                _buffer = enlarged;
            }
        }

        data.CopyTo(_buffer.AsSpan(_end));
        _end += data.Length;

        // 新数据可能让之前"差几个字节"的候选位置变成完整匹配,所以不要越过未验证区域
        if (_scan < _start + 4) _scan = _start + 4;
        if (_scan > _end) _scan = _end; // 后面会立即重新修正
    }

    private void Compact()
    {
        if (_start == 0) return;
        var count = Count;
        if (count > 0) Buffer.BlockCopy(_buffer, _start, _buffer, 0, count);
        _scan -= _start;
        _start = 0;
        _end = count;
        if (_scan < 4) _scan = 4;
    }

    /// <summary>
    /// 取出一个完整的访问单元;没有完整单元时返回 false 且不修改缓冲。
    /// </summary>
    public bool TryTake(out byte[] accessUnit)
    {
        accessUnit = [];

        if (_scan < _start + 4) _scan = _start + 4;

        while (_scan + 3 < _end)
        {
            if (_buffer[_scan] != 0 || _buffer[_scan + 1] != 0 || _buffer[_scan + 2] != 1)
            {
                _scan += 1;
                continue;
            }

            if ((_buffer[_scan + 3] & 0x1F) != 9) // 不是 AUD
            {
                _scan += 1;
                continue;
            }

            var boundary = _scan;
            // 4 字节起始码:前面的 0 属于新单元
            if (boundary > _start && _buffer[boundary - 1] == 0) boundary -= 1;

            // 边界不能落在当前单元的前 4 个字节里(那是本单元自己的 AUD 起始码)
            if (boundary - _start < 4)
            {
                _scan += 1;
                continue;
            }

            var length = boundary - _start;
            accessUnit = new byte[length];
            Buffer.BlockCopy(_buffer, _start, accessUnit, 0, length);

            _start = boundary;
            _scan = _start + 4;

            if (_start == _end)
            {
                // 缓冲空了:重置,避免下标无限增大
                _start = _end = 0;
                _scan = 4;
            }

            return true;
        }

        return false;
    }
}
