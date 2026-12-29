using System;
using System.Runtime.InteropServices;
using System.IO;
using P=System.IntPtr;
class Compiler {
 [DllImport("d3dcompiler_47.dll")] static extern int D3DCompile(byte[] source,UIntPtr size,string file,P defines,P include,string entry,string profile,int flags,int flags2,out P code,out P errors);
 delegate P Blob(P obj);
 static P Get(P obj,int slot){
  return ((Blob)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(Marshal.ReadIntPtr(obj),slot*P.Size),typeof(Blob)))(obj);
 }
 static void Main(string[] args){
  foreach(string name in args){
   string file=name=="Down2x"?"Gaussian":name;
   string prefix=name=="Down2x"?"#define DOWN2X 1\n":"";
   string source=File.ReadAllText(file+".hlsl");
   const string corners="#include \"Corners.hlsli\"";
   if(source.Contains(corners)) source=source.Replace(corners,File.ReadAllText("Corners.hlsli"));
   var bytes=System.Text.Encoding.ASCII.GetBytes(prefix+source);
   P code,err;
   int hr=D3DCompile(bytes,(UIntPtr)bytes.Length,name,P.Zero,P.Zero,"main","cs_5_0",32768,0,out code,out err);
   if(hr<0)throw new Exception(name+": "+(err!=P.Zero?Marshal.PtrToStringAnsi(Get(err,3)):hr.ToString()));
   byte[] data=new byte[Get(code,4).ToInt32()];
   Marshal.Copy(Get(code,3),data,0,data.Length);
   File.WriteAllBytes(name+".cso",data);
   Marshal.Release(code);
   if(err!=P.Zero)Marshal.Release(err);
  }
 }
}
