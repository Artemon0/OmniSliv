using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using WinRT;
using Windows.Foundation;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace OmniDesk.Services.PhoneCam;

public sealed class FrameConverter
{
	[ComImport]
	[Guid("5B0D3235-4DBA-4D44-865E-8F1D0E4FD04D")]
	[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
	private interface IMemoryBufferByteAccess
	{
		unsafe void GetBuffer(out byte* buffer, out uint capacity);
	}

	private byte[] _nv12 = Array.Empty<byte>();

	public async Task<ReadOnlyMemory<byte>> Convert(byte[] jpeg, int length, int width, int height, bool cover)
	{
		using MemoryStream ms = new MemoryStream(jpeg, 0, length, writable: false);
		using IRandomAccessStream ras = ms.AsRandomAccessStream();
		BitmapDecoder dec = await BitmapDecoder.CreateAsync(BitmapDecoder.JpegDecoderId, ras);
		int sw = (int)dec.OrientedPixelWidth;
		int sh = (int)dec.OrientedPixelHeight;
		if (sw <= 0 || sh <= 0)
		{
			throw new InvalidDataException("Пустой кадр");
		}
		double scale = (cover ? Math.Max((double)width / (double)sw, (double)height / (double)sh) : Math.Min((double)width / (double)sw, (double)height / (double)sh));
		int tw = Math.Max(2, (int)Math.Round((double)sw * scale) & -2);
		int th = Math.Max(2, (int)Math.Round((double)sh * scale) & -2);
		BitmapTransform t = new BitmapTransform
		{
			ScaledWidth = (uint)tw,
			ScaledHeight = (uint)th,
			InterpolationMode = BitmapInterpolationMode.Linear
		};
		int cw = tw;
		int ch = th;
		if (cover)
		{
			cw = Math.Min(width, tw);
			ch = Math.Min(height, th);
			t.Bounds = new BitmapBounds
			{
				X = (uint)((tw - cw) / 2),
				Y = (uint)((th - ch) / 2),
				Width = (uint)cw,
				Height = (uint)ch
			};
		}
		int ox = ((width - cw) / 2) & -2;
		int oy = ((height - ch) / 2) & -2;
		using SoftwareBitmap bmp = await dec.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Ignore, t, ExifOrientationMode.RespectExifOrientation, ColorManagementMode.DoNotColorManage);
		int size = width * height * 3 / 2;
		if (_nv12.Length != size)
		{
			_nv12 = new byte[size];
		}
		Span<byte> y = _nv12.AsSpan(0, width * height);
		Span<byte> uv = _nv12.AsSpan(width * height);
		if (cw != width || ch != height)
		{
			y.Fill(16);
			uv.Fill(128);
		}
		Fill(bmp, cw, ch, width, height, ox, oy);
		return _nv12.AsMemory(0, size);
	}

	private unsafe void Fill(SoftwareBitmap bmp, int cw, int ch, int width, int height, int ox, int oy)
	{
		using BitmapBuffer buf = bmp.LockBuffer(BitmapBufferAccessMode.Read);
		BitmapPlaneDescription plane = buf.GetPlaneDescription(0);
		using IMemoryBufferReference reference = buf.CreateReference();
		IMemoryBufferByteAccess access = reference.As<IMemoryBufferByteAccess>();
		access.GetBuffer(out var data, out var _);
		int bw = Math.Min(cw, plane.Width) & -2;
		int bh = Math.Min(ch, plane.Height) & -2;
		fixed (byte* dst = _nv12)
		{
			Bgra(data + plane.StartIndex, plane.Stride, bw, bh, dst, width, height, ox, oy);
		}
	}

	private unsafe static void Bgra(byte* src, int stride, int w, int h, byte* dst, int dw, int dh, int ox, int oy)
	{
		byte* uvBase = dst + dw * dh;
		Parallel.For(0, h / 2, (int j) =>
		{
			for (int i = 0; i < 2; i++)
			{
				byte* ptr = src + (j * 2 + i) * stride;
				byte* ptr2 = dst + (oy + j * 2 + i) * dw + ox;
				for (int k = 0; k < w; k++)
				{
					int num = ptr[k * 4];
					int num2 = ptr[k * 4 + 1];
					int num3 = ptr[k * 4 + 2];
					ptr2[k] = (byte)((66 * num3 + 129 * num2 + 25 * num + 128 >> 8) + 16);
				}
			}
			byte* ptr3 = src + j * 2 * stride;
			byte* ptr4 = ptr3 + stride;
			byte* ptr5 = uvBase + (oy / 2 + j) * dw + ox;
			for (int l = 0; l < w / 2; l++)
			{
				int num4 = l * 8;
				int num5 = ptr3[num4] + ptr3[num4 + 4] + ptr4[num4] + ptr4[num4 + 4];
				int num6 = ptr3[num4 + 1] + ptr3[num4 + 5] + ptr4[num4 + 1] + ptr4[num4 + 5];
				int num7 = ptr3[num4 + 2] + ptr3[num4 + 6] + ptr4[num4 + 2] + ptr4[num4 + 6];
				num7 >>= 2;
				num6 >>= 2;
				num5 >>= 2;
				ptr5[l * 2] = (byte)((-38 * num7 - 74 * num6 + 112 * num5 + 128 >> 8) + 128);
				ptr5[l * 2 + 1] = (byte)((112 * num7 - 94 * num6 - 18 * num5 + 128 >> 8) + 128);
			}
		});
	}
}
