using System;
using System.IO;

public class BPReformData
{
	public BPReformRect[] rects;

	public uint customReformColorMask;

	public uint[] customReformColors;

	public const int kCustomReformColorCount = 16;

	public const int kMaxReformCount = 2930400;

	public int reformCount
	{
		get
		{
			int num = 0;
			if (rects != null)
			{
				for (int i = 0; i < rects.Length; i++)
				{
					num += rects[i].count;
				}
			}
			return num;
		}
	}

	public int undecalReformCount
	{
		get
		{
			int num = 0;
			if (rects != null)
			{
				for (int i = 0; i < rects.Length; i++)
				{
					if ((rects[i].data & 0xE0) >> 5 == 7)
					{
						num += rects[i].count;
					}
				}
			}
			return num;
		}
	}

	public BPReformData()
	{
		customReformColorMask = 0u;
		customReformColors = new uint[16];
		rects = new BPReformRect[0];
	}

	public void Import(BinaryReader r)
	{
		r.ReadByte();
		int num = r.ReadInt32();
		if (num < 0 || num > 2930400)
		{
			throw new Exception("Invalid Reform Count");
		}
		rects = new BPReformRect[num];
		for (int i = 0; i < num; i++)
		{
			rects[i].Import(r);
		}
		customReformColorMask = r.ReadUInt32();
		customReformColors = new uint[16];
		int num2 = r.ReadInt32();
		for (int j = 0; j < num2; j++)
		{
			uint num3 = r.ReadUInt32();
			if (j < 2930400)
			{
				customReformColors[j] = num3;
			}
		}
	}

	public void Export(BinaryWriter w)
	{
		w.Write((byte)0);
		int num = ((rects != null) ? rects.Length : 0);
		w.Write(num);
		for (int i = 0; i < num; i++)
		{
			rects[i].Export(w);
		}
		w.Write(customReformColorMask);
		int num2 = ((customReformColorMask != 0 && customReformColors != null) ? customReformColors.Length : 0);
		w.Write(num2);
		for (int j = 0; j < num2; j++)
		{
			w.Write(customReformColors[j]);
		}
	}

	public void Free()
	{
		rects = null;
		customReformColors = null;
	}
}
