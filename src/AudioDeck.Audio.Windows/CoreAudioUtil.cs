using System.Runtime.InteropServices;
using AudioDeck.Audio.Windows.Interop;

namespace AudioDeck.Audio.Windows;

internal static class CoreAudioUtil
{
    public static object Activate(IMMDevice device, Guid iid)
    {
        HResult.Check(device.Activate(ref iid, ClsCtx.All, IntPtr.Zero, out var instance));
        return instance;
    }

    public static string? ReadFriendlyName(IMMDevice device)
    {
        if (device.OpenPropertyStore(0 /* STGM_READ */, out var store) < 0)
        {
            return null;
        }

        try
        {
            var key = PropertyKey.DeviceFriendlyName;
            if (store.GetValue(ref key, out var value) < 0)
            {
                return null;
            }

            try
            {
                return value.VarType == PropVariant.VT_LPWSTR ? Marshal.PtrToStringUni(value.Value) : null;
            }
            finally
            {
                _ = NativeMethods.PropVariantClear(ref value);
            }
        }
        finally
        {
            Marshal.FinalReleaseComObject(store);
        }
    }

    public static void Release<T>(ref T? comObject)
        where T : class
    {
        var obj = comObject;
        comObject = null;
        if (obj is not null && Marshal.IsComObject(obj))
        {
            Marshal.FinalReleaseComObject(obj);
        }
    }
}
