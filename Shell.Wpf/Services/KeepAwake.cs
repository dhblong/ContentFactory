using System.Runtime.InteropServices;

namespace ContentFactory.Shell.Wpf.Services;

/// <summary>Giữ cho máy không tự ngủ trong lúc viết bài. Màn hình vẫn được tắt.</summary>
public interface IKeepAwake
{
    void Set(bool awake);
}

public sealed class WindowsKeepAwake : IKeepAwake
{
    private const uint Continuous = 0x80000000;
    private const uint SystemRequired = 0x00000001;

    // Windows gắn yêu cầu này với luồng gọi; ViewModel luôn gọi từ luồng giao diện.
    public void Set(bool awake) => _ = SetThreadExecutionState(awake ? Continuous | SystemRequired : Continuous);

    [DllImport("kernel32.dll")]
    private static extern uint SetThreadExecutionState(uint flags);
}
