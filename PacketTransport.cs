using System;
using System.Runtime.InteropServices;

interface IPacketTransport
{
    int Open(string filter);
    bool Receive(byte[] buffer, out uint length, ref Addr address);
    (bool ok, uint sent, int error) Send(byte[] buffer, int length, Addr address);
    int ReceiveError { get; }
    bool Shutdown();
    void Close();
}
sealed class WinDivertTransport : IPacketTransport
{
    public bool AllowDriverLoad;
    IntPtr handle;
    public int ReceiveError { get; private set; }
    public int Open(string filter)
    {
        handle=N.WinDivertOpen(filter,0,0,AllowDriverLoad?0ul:0x10ul);
        if(handle==new IntPtr(-1)){int error=Marshal.GetLastWin32Error();handle=IntPtr.Zero;return error;}
        if(!N.WinDivertSetParam(handle,0,8192)||!N.WinDivertSetParam(handle,2,8*1024*1024)){int error=Marshal.GetLastWin32Error();Close();return error;}
        return 0;
    }
    public bool Receive(byte[] buffer,out uint length,ref Addr address){bool ok=N.WinDivertRecv(handle,buffer,(uint)buffer.Length,out length,ref address);ReceiveError=ok?0:Marshal.GetLastWin32Error();return ok;}
    public (bool ok,uint sent,int error) Send(byte[] buffer,int length,Addr address){bool ok=N.WinDivertSend(handle,buffer,(uint)length,out uint sent,ref address);return(ok,sent,ok?0:Marshal.GetLastWin32Error());}
    public bool Shutdown()=>N.WinDivertShutdown(handle,N.ShutdownReceive);
    public void Close(){if(handle!=IntPtr.Zero){N.WinDivertClose(handle);handle=IntPtr.Zero;}}
}
