using System;
using System.Drawing;
using P = System.IntPtr;

sealed partial class Glass
{
    void ComputeTaps(float sigma)
    {
        if (tapSigma == sigma) return;
        tapSigma = sigma;
        int r = Math.Min(48, (int)Math.Ceiling(3.5 * sigma));
        tapPairs = (r + 1) >> 1;
        double inv2s2 = -0.5 / (sigma * sigma), tot = 1.0;
        for (int i = 0; i < tapPairs; i++)
        {
            int a = 2 * i + 1, b = 2 * i + 2;
            double wa = Math.Exp(a * a * inv2s2);
            double wb = b <= r ? Math.Exp(b * b * inv2s2) : 0.0;
            double wt = wa + wb;
            tapOff[i] = (float)((a * wa + b * wb) / wt);
            tapW[i] = (float)wt;
            tot += 2.0 * wt;
        }
        tapInvTotal = (float)(1.0 / tot);
    }

    unsafe void BlurPass(P shader, P inputView, P outUav, float roiX, float roiY, int inW, int inH, int outW, int outH, float maxX, float maxY, float ax, float ay, float sigma)
    {
        float* cb = stackalloc float[112];
        cb[0] = roiX; cb[1] = roiY; cb[2] = 1f / inW; cb[3] = 1f / inH;
        int* cbi = (int*)cb;
        cbi[4] = outW; cbi[5] = outH;
        cb[6] = maxX; cb[7] = maxY;
        if (sigma > 0f)
        {
            ComputeTaps(sigma);
            cbi[8] = tapPairs; cb[9] = tapInvTotal; cb[10] = ax; cb[11] = ay;
            for (int i = 0; i < tapPairs; i++)
            {
                int b = 12 + i * 4;
                cb[b] = tapOff[i]; cb[b + 1] = tapW[i]; cb[b + 2] = 0f; cb[b + 3] = 0f;
            }
        }
        else { cbi[8] = 0; cb[9] = cb[10] = cb[11] = 0f; }
        gpu.UploadFn(gpu.Ctx, gpu.BlurConstants, 0, P.Zero, (P)cb, 0, 0);
        gpu.SetTexturesFn(gpu.Ctx, 0, 1, ref inputView);
        gpu.SetTargetFn(gpu.Ctx, 0, 1, ref outUav, P.Zero);
        gpu.BindFn(gpu.Ctx, shader, P.Zero, 0);
        gpu.RunFn(gpu.Ctx, (outW + 15) / 16, (outH + 15) / 16, 1);
        P none = P.Zero;
        gpu.SetTargetFn(gpu.Ctx, 0, 1, ref none, P.Zero);
        gpu.SetTexturesFn(gpu.Ctx, 0, 1, ref none);
    }

    void FreeBlur()
    {
        GpuCore.Free(ref scratchView); GpuCore.Free(ref scratchOut); GpuCore.Free(ref scratch);
        GpuCore.Free(ref shoulderView); GpuCore.Free(ref shoulderOut); GpuCore.Free(ref shoulder);
        GpuCore.Free(ref halfAView); GpuCore.Free(ref halfAOut); GpuCore.Free(ref halfA);
        GpuCore.Free(ref halfBView); GpuCore.Free(ref halfBOut); GpuCore.Free(ref halfB);
        GpuCore.Free(ref fullWideView); GpuCore.Free(ref fullWideOut); GpuCore.Free(ref fullWide);
        blurAllocW = blurAllocH = scratchAllocW = scratchAllocH = 0;
        cachedSigma = -1; cachedRoi = Rectangle.Empty;
    }

    void ReserveBlur(int bw, int bh, bool needHalf, bool needFullWide)
    {
        if (bw > blurAllocW || bh > blurAllocH)
        {
            FreeBlur();
            blurAllocW = bw; blurAllocH = bh;
            shoulder = gpu.Texture(bw, bh, 136, 10);
            shoulderView = gpu.ViewOf(shoulder, false);
            shoulderOut = gpu.ViewOf(shoulder, true);
        }
        if (needHalf && halfA == P.Zero)
        {
            int hw = Math.Max(1, blurAllocW / 2), hh = Math.Max(1, blurAllocH / 2);
            halfA = gpu.Texture(hw, hh, 136, 10); halfAView = gpu.ViewOf(halfA, false); halfAOut = gpu.ViewOf(halfA, true);
            halfB = gpu.Texture(hw, hh, 136, 10); halfBView = gpu.ViewOf(halfB, false); halfBOut = gpu.ViewOf(halfB, true);
        }
        if (needFullWide && fullWide == P.Zero)
        {
            fullWide = gpu.Texture(blurAllocW, blurAllocH, 136, 10);
            fullWideView = gpu.ViewOf(fullWide, false); fullWideOut = gpu.ViewOf(fullWide, true);
        }
    }

    void ReserveScratch(int sw, int sh)
    {
        if (sw <= scratchAllocW && sh <= scratchAllocH) return;
        GpuCore.Free(ref scratchView); GpuCore.Free(ref scratchOut); GpuCore.Free(ref scratch);
        scratchAllocW = sw; scratchAllocH = sh;
        scratch = gpu.Texture(sw, sh, 136, 10);
        scratchView = gpu.ViewOf(scratch, false);
        scratchOut = gpu.ViewOf(scratch, true);
    }

    void EnsureBlur(float sigma, int ox, int oy, int w, int h)
    {
        const int pad = 104, slack = 104;
        int nl = Math.Max(0, ox - pad), nt = Math.Max(0, oy - pad);
        int nr = Math.Min(sceneW, ox + w + pad), nb = Math.Min(sceneH, oy + h + pad);
        if (nr <= nl) { nl = 0; nr = sceneW; }
        if (nb <= nt) { nt = 0; nb = sceneH; }
        Rectangle need = Rectangle.FromLTRB(nl, nt, nr, nb);

        if (cachedSigma == sigma && cachedRoi.Contains(need))
        {
            P wideV = cachedHalfRes ? halfAView : fullWideView;
            gpu.SetTexturesFn(gpu.Ctx, 1, 1, ref wideV);
            gpu.SetTexturesFn(gpu.Ctx, 2, 1, ref shoulderView);
            return;
        }

        int l = Math.Max(0, need.Left - slack), t = Math.Max(0, need.Top - slack);
        int r = Math.Min(sceneW, need.Right + slack), b = Math.Min(sceneH, need.Bottom + slack);
        int rw = (r - l + 1) & ~1, rh = (b - t + 1) & ~1;
        // Pad the last texel on odd-sized scenes instead of dropping the border.
        l = Math.Max(0, Math.Min(l, sceneW - rw));
        t = Math.Max(0, Math.Min(t, sceneH - rh));
        Rectangle roi = new Rectangle(l, t, rw, rh);

        int allocW = Math.Min((sceneW + 1) & ~1, Math.Max(roi.Width, (w + 2 * (pad + slack) + 1) & ~1));
        int allocH = Math.Min((sceneH + 1) & ~1, Math.Max(roi.Height, (h + 2 * (pad + slack) + 1) & ~1));
        float narrow = sigma * 0.33f;
        bool useHalf = sigma >= 2.2f && (roi.Width & 1) == 0 && (roi.Height & 1) == 0;
        int rN = Math.Min(48, (int)Math.Ceiling(3.5 * narrow));
        int rPad = useHalf ? rN : Math.Min(48, (int)Math.Ceiling(3.5 * sigma));
        int xTop = Math.Max(0, roi.Top - rPad);
        int xBot = Math.Min(sceneH, roi.Bottom + rPad);
        int xH = xBot - xTop;
        int offY = roi.Top - xTop;

        ReserveBlur(allocW, allocH, useHalf, !useHalf);
        ReserveScratch(allocW, Math.Min(sceneH, Math.Max(allocH + 32, xH)));

        P none = P.Zero;
        gpu.SetTexturesFn(gpu.Ctx, 0, 1, ref none);
        gpu.SetTexturesFn(gpu.Ctx, 1, 1, ref none);
        gpu.SetTexturesFn(gpu.Ctx, 2, 1, ref none);
        gpu.SetTargetFn(gpu.Ctx, 0, 1, ref none, P.Zero);
        P bcb = gpu.BlurConstants;
        gpu.SetConstFn(gpu.Ctx, 0, 1, ref bcb);

        BlurPass(gpu.Gaussian, sourceView, scratchOut, roi.Left, xTop, sceneW, sceneH, roi.Width, xH, sceneW - 0.5f, sceneH - 0.5f, 1f, 0f, narrow);
        BlurPass(gpu.Gaussian, scratchView, shoulderOut, 0, offY, scratchAllocW, scratchAllocH, roi.Width, roi.Height, roi.Width - 0.5f, xH - 0.5f, 0f, 1f, narrow);

        if (useHalf)
        {
            int hw = roi.Width / 2, hh = roi.Height / 2;
            int allocHW = blurAllocW / 2, allocHH = blurAllocH / 2;
            float sH = (float)Math.Sqrt(Math.Max(0.01, sigma * sigma - narrow * narrow - 0.8)) * 0.5f;
            BlurPass(gpu.Down2x, shoulderView, halfAOut, 0, 0, blurAllocW, blurAllocH, hw, hh, roi.Width - 0.5f, roi.Height - 0.5f, 0f, 0f, 0f);
            BlurPass(gpu.Gaussian, halfAView, halfBOut, 0, 0, allocHW, allocHH, hw, hh, hw - 0.5f, hh - 0.5f, 1f, 0f, sH);
            BlurPass(gpu.Gaussian, halfBView, halfAOut, 0, 0, allocHW, allocHH, hw, hh, hw - 0.5f, hh - 0.5f, 0f, 1f, sH);
        }
        else
        {
            BlurPass(gpu.Gaussian, sourceView, scratchOut, roi.Left, xTop, sceneW, sceneH, roi.Width, xH, sceneW - 0.5f, sceneH - 0.5f, 1f, 0f, sigma);
            BlurPass(gpu.Gaussian, scratchView, fullWideOut, 0, offY, scratchAllocW, scratchAllocH, roi.Width, roi.Height, roi.Width - 0.5f, xH - 0.5f, 0f, 1f, sigma);
        }

        cachedSigma = sigma; cachedRoi = roi; cachedHalfRes = useHalf;
        P cb = gpu.Constants;
        gpu.SetConstFn(gpu.Ctx, 0, 1, ref cb);
        gpu.SetTexturesFn(gpu.Ctx, 0, 1, ref sourceView);
        P wideOut = useHalf ? halfAView : fullWideView;
        gpu.SetTexturesFn(gpu.Ctx, 1, 1, ref wideOut);
        gpu.SetTexturesFn(gpu.Ctx, 2, 1, ref shoulderView);
    }
}
