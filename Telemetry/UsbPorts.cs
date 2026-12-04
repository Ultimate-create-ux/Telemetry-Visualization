using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace Telemetry
{
    static class UsbPorts
    {
        static readonly Guid PortClass=new Guid("4D36E978-E325-11CE-BFC1-08002BE10318");

        [StructLayout(LayoutKind.Sequential)]
        struct Device
        {
            public uint Size;
            public Guid ClassGuid;
            public uint Instance;
            public IntPtr Reserved;
        }

        [DllImport("setupapi.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        static extern IntPtr SetupDiGetClassDevs(ref Guid classGuid,string enumerator,IntPtr parent,uint flags);
        [DllImport("setupapi.dll",SetLastError=true)]
        static extern bool SetupDiEnumDeviceInfo(IntPtr set,uint index,ref Device device);
        [DllImport("setupapi.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        static extern bool SetupDiGetDeviceInstanceId(IntPtr set,ref Device device,StringBuilder value,int capacity,out int required);
        [DllImport("setupapi.dll",SetLastError=true)]
        static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);

        public static List<string> Present()
        {
            const uint Present=2;
            var result=new List<string>();
            var type=PortClass;
            IntPtr set=SetupDiGetClassDevs(ref type,"USB",IntPtr.Zero,Present);
            if(set==new IntPtr(-1))return result;
            try
            {
                var id=new StringBuilder(512);
                var device=new Device{Size=(uint)Marshal.SizeOf(typeof(Device))};
                for(uint i=0;SetupDiEnumDeviceInfo(set,i,ref device);i++)
                {
                    int required;id.Clear();
                    if(SetupDiGetDeviceInstanceId(set,ref device,id,id.Capacity,out required)) result.Add(id.ToString());
                }
            }
            finally{SetupDiDestroyDeviceInfoList(set);}
            return result;
        }
    }
}
