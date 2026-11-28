# Read-only: reads settings from the NVIDIA base profile. Calls no writing NVAPI function.
Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class NvR
{
    [DllImport("nvapi64.dll", EntryPoint = "nvapi_QueryInterface", CallingConvention = CallingConvention.Cdecl)]
    static extern IntPtr Q(uint id);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Call();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Open(out IntPtr s);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Sess(IntPtr s);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Prof(IntPtr s, out IntPtr p);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Get(IntPtr s, IntPtr p, uint id, IntPtr buf);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Get2(IntPtr s, IntPtr p, uint id, IntPtr buf, ref uint x);
    static T F<T>(uint id) where T : class { return (T)(object)Marshal.GetDelegateForFunctionPointer(Q(id), typeof(T)); }
    public static void Run(uint[] ids)
    {
        Console.WriteLine("init " + F<Call>(0x0150E828)());
        IntPtr s;
        Console.WriteLine("session " + F<Open>(0x0694D52E)(out s));
        Console.WriteLine("load " + F<Sess>(0x375DBD6B)(s));
        IntPtr b, g = IntPtr.Zero;
        Console.WriteLine("base " + F<Prof>(0xDA8466A0)(s, out b));
        IntPtr q = Q(0x617BFF9F);
        if (q != IntPtr.Zero) Console.WriteLine("currentGlobal " + ((Prof)Marshal.GetDelegateForFunctionPointer(q, typeof(Prof)))(s, out g) + " same=" + (g == b));
        foreach (uint id in ids)
        {
            IntPtr buf = Marshal.AllocHGlobal(12320);
            Marshal.Copy(new byte[12320], 0, buf, 12320);
            Marshal.WriteInt32(buf, 0, 0x00013020);
            uint x = 0;
            IntPtr q2 = Q(0xEA99498D); // neuere Lesefunktion mit einem Zusatzparameter
            int st = q2 != IntPtr.Zero ? ((Get2)Marshal.GetDelegateForFunctionPointer(q2, typeof(Get2)))(s, b, id, buf, ref x) : F<Get>(0x73BF8338)(s, b, id, buf);
            Console.WriteLine("0x" + id.ToString("X8") + " status=" + st + " name='" + Marshal.PtrToStringUni(buf + 4) + "' id=0x" + Marshal.ReadInt32(buf, 4100).ToString("X")
                + " type=" + Marshal.ReadInt32(buf, 4104) + " location=" + Marshal.ReadInt32(buf, 4108)
                + " isCurPredef=" + Marshal.ReadInt32(buf, 4112) + " isPredefValid=" + Marshal.ReadInt32(buf, 4116)
                + " predef=0x" + Marshal.ReadInt32(buf, 4120).ToString("X") + " current=0x" + Marshal.ReadInt32(buf, 8220).ToString("X"));
            Marshal.FreeHGlobal(buf);
        }
        F<Sess>(0xDAD9CFF8)(s);
        F<Call>(0xD22BDD7E)();
    }
}
'@
[NvR]::Run([uint32[]](0x00634291, 0x10E41DF3, 0x10E41E01, 0x10E41DF1, 0x10E41DF7))
