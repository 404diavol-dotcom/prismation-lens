using System;
using System.Runtime.InteropServices;

// Pure Win32 GDI cursor silhouette extractor & dual-sigma oil baker.
// Zero System.Windows.Forms / System.Drawing Bitmap allocations; bit-for-bit identical Oil map.
sealed class PointerMask {
    [StructLayout(LayoutKind.Sequential)]
    struct Icon { public int IsIcon,HotX,HotY; public IntPtr Mask,Color; }
    [StructLayout(LayoutKind.Sequential)]
    struct BitmapInfo { public int Type,Width,Height,Pitch; public short Planes,Bits; public IntPtr Data; }
    [StructLayout(LayoutKind.Sequential)]
    struct RECT { public int Left,Top,Right,Bottom; }
    [DllImport("user32")] static extern IntPtr GetCursor();
    [DllImport("user32")] static extern IntPtr LoadCursorW(IntPtr inst,IntPtr id);
    [DllImport("user32")] static extern bool GetIconInfo(IntPtr cursor,out Icon info);
    [DllImport("user32")] static extern bool DrawIconEx(IntPtr dc,int x,int y,IntPtr cursor,int w,int h,int step,IntPtr brush,int flags);
    [DllImport("user32")] static extern int FillRect(IntPtr dc,ref RECT r,IntPtr brush);
    [DllImport("gdi32",EntryPoint="GetObjectW")] static extern int GetBitmap(IntPtr h,int len,out BitmapInfo info);
    [DllImport("gdi32")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32")] static extern IntPtr CreateDIBSection(IntPtr dc,int[] info,uint usage,out IntPtr bits,IntPtr section,uint offset);
    [DllImport("gdi32")] static extern IntPtr SelectObject(IntPtr dc,IntPtr obj);
    [DllImport("gdi32")] static extern IntPtr GetStockObject(int fn);
    [DllImport("gdi32")] static extern bool DeleteObject(IntPtr h);
    [DllImport("gdi32")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32")] static extern bool GdiFlush();

    public const int Side=256,Pad=16;
    public readonly byte[] Oil=new byte[Side*Side*2];
    public int Width,Height,OffsetX,OffsetY;
    public float Ratio;

    public static PointerMask DefaultArrow(){
        return Read(LoadCursorW(IntPtr.Zero,(IntPtr)32512)); // IDC_ARROW
    }
    public static PointerMask Current(){
        var handle=GetCursor();
        PointerMask m=handle!=IntPtr.Zero?Read(handle):null;
        return m??DefaultArrow();
    }
    [ThreadStatic] static PointerMask last;
    byte[] coverage;
    int stridePx;

    public static unsafe PointerMask Read(IntPtr cursor){
        if(cursor==IntPtr.Zero)return null;
        Icon icon;
        if(!GetIconInfo(cursor,out icon))return null;
        try{
            BitmapInfo bm;
            bool mono=icon.Color==IntPtr.Zero;
            if(GetBitmap(mono?icon.Mask:icon.Color,Marshal.SizeOf(typeof(BitmapInfo)),out bm)==0)return null;
            int w=bm.Width,h=mono?bm.Height/2:bm.Height;
            if(w<1 || h<1 || w>2048 || h>2048)return null;

            IntPtr dc=CreateCompatibleDC(IntPtr.Zero);
            if(dc==IntPtr.Zero)return null;
            IntPtr bits;
            IntPtr dib=CreateDIBSection(dc,new int[]{40,w,-(2*h),2097153,0,0,0,0,0,0},0,out bits,IntPtr.Zero,0);
            if(dib==IntPtr.Zero){DeleteDC(dc);return null;}
            IntPtr old=SelectObject(dc,dib);
            try{
                // Top half black (already zero-initialized by CreateDIBSection), bottom half white
                RECT whiteRect=new RECT{Left=0,Top=h,Right=w,Bottom=2*h};
                FillRect(dc,ref whiteRect,GetStockObject(0/*WHITE_BRUSH*/));
                if(!DrawIconEx(dc,0,0,cursor,w,h,0,IntPtr.Zero,3) ||
                   !DrawIconEx(dc,0,h,cursor,w,h,0,IntPtr.Zero,3))return null;
                GdiFlush();

                int* pix=(int*)bits;
                int count=w*h;
                var cov=new byte[count];
                int left=w,top=h,right=-1,bottom=-1;
                for(int i=0;i<count;i++){
                    int alpha=255-Math.Max(0,(pix[i+count]&255)-(pix[i]&255));
                    int v=Math.Max(0,Math.Min(255,(alpha-68)*2));
                    cov[i]=(byte)v;
                    if(v<35)continue;
                    int x=i%w,y=i/w;
                    if(x<left)left=x;if(x>right)right=x;
                    if(y<top)top=y;if(y>bottom)bottom=y;
                }
                if(right<left)return null;
                int cw=right-left+1, ch=bottom-top+1;
                int ox=left-icon.HotX, oy=top-icon.HotY;
                if(last!=null && last.Width==cw && last.Height==ch &&
                   last.OffsetX==ox && last.OffsetY==oy &&
                   last.coverage.Length==count && last.stridePx==w){
                    int i=0;
                    while(i<count && last.coverage[i]==cov[i])i++;
                    if(i==count)return last;
                }
                var result=new PointerMask{stridePx=w,coverage=cov,Width=cw,Height=ch,OffsetX=ox,OffsetY=oy};
                result.Bake(cov,w,left,top);
                last=result;
                return result;
            }finally{
                SelectObject(dc,old);DeleteObject(dib);DeleteDC(dc);
            }
        }finally{
            if(icon.Mask!=IntPtr.Zero)DeleteObject(icon.Mask);
            if(icon.Color!=IntPtr.Zero)DeleteObject(icon.Color);
        }
    }

    void Bake(byte[] pixels,int stride,int left,int top){
        Ratio=Math.Min(1f,(Side-2f*Pad)/Math.Max(Width,Height));
        int w=(int)Math.Ceiling(Width*Ratio),h=(int)Math.Ceiling(Height*Ratio);
        int len=w+2*Pad,rows=h+2*Pad;
        // Allocate only the active len*rows patch instead of full 256*256 LOH array!
        var src=new float[len*rows];
        for(int y=0;y<h;y++){
            int sy=(top+(int)(y/Ratio))*stride+left;
            int dy=(Pad+y)*len+Pad;
            for(int x=0;x<w;x++)
                src[dy+x]=pixels[sy+(int)(x/Ratio)];
        }
        float sigma=Math.Min(2.0f,.33f+.020f*h);
        var tmp=new float[len*rows];
        Filter(src,tmp,len,rows,sigma,0);
        Filter(src,tmp,len,rows,sigma*2.45f,1);
    }
    void Filter(float[] src,float[] tmp,int w,int h,float sigma,int channel){
        int r=(int)Math.Ceiling(3*sigma);
        var kernel=new float[2*r+1];float sum=0;
        for(int k=-r;k<=r;k++){float q=(float)Math.Exp(-.5*k*k/(sigma*sigma));kernel[k+r]=q;sum+=q;}
        for(int k=0;k<kernel.Length;k++)kernel[k]/=sum;
        for(int y=0;y<h;y++){
            int row=y*w;
            for(int x=0;x<w;x++){
                float v=0;
                int lo=Math.Max(-x,-r),hi=Math.Min(w-1-x,r);
                for(int k=lo;k<=hi;k++)v+=src[row+x+k]*kernel[k+r];
                tmp[row+x]=v;
            }
        }
        for(int y=0;y<h;y++){
            int outRow=y*Side;
            int lo=Math.Max(-y,-r),hi=Math.Min(h-1-y,r);
            for(int x=0;x<w;x++){
                float v=0;
                for(int k=lo;k<=hi;k++)v+=tmp[(y+k)*w+x]*kernel[k+r];
                Oil[2*(outRow+x)+channel]=(byte)Math.Min(255,v+.5f);
            }
        }
    }
}
