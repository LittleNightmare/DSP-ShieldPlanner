using System;
using System.IO;
using UnityEngine;

public class PlanetGrid
{
	public EGridType type;

	public int segment;

	public Quaternion rotation;

	public const float kAltGrid = 1.3333333f;

	public const float kAltShift = 0.2f;

	private static Vector3[] tmp_snaps;

	public static int[] segmentTable = new int[512]
	{
		1, 4, 4, 4, 4, 4, 4, 4, 8, 8,
		8, 8, 8, 8, 8, 8, 16, 16, 16, 16,
		20, 20, 20, 20, 20, 20, 20, 20, 32, 32,
		32, 32, 32, 32, 32, 32, 32, 32, 32, 32,
		40, 40, 40, 40, 40, 40, 40, 40, 40, 40,
		40, 40, 40, 40, 60, 60, 60, 60, 60, 60,
		60, 60, 60, 60, 60, 60, 60, 60, 60, 60,
		60, 60, 60, 80, 80, 80, 80, 80, 80, 80,
		80, 80, 80, 80, 80, 80, 80, 80, 80, 80,
		80, 100, 100, 100, 100, 100, 100, 100, 100, 100,
		100, 100, 100, 100, 100, 100, 100, 100, 100, 100,
		100, 100, 100, 100, 120, 120, 120, 120, 120, 120,
		120, 120, 120, 120, 120, 120, 120, 120, 120, 120,
		120, 120, 120, 120, 120, 120, 120, 120, 120, 120,
		160, 160, 160, 160, 160, 160, 160, 160, 160, 160,
		160, 160, 160, 160, 160, 160, 160, 160, 160, 160,
		160, 160, 160, 160, 160, 160, 160, 160, 160, 160,
		160, 160, 160, 160, 160, 160, 160, 200, 200, 200,
		200, 200, 200, 200, 200, 200, 200, 200, 200, 200,
		200, 200, 200, 200, 200, 200, 200, 200, 200, 200,
		200, 200, 200, 200, 200, 200, 200, 200, 200, 200,
		200, 200, 200, 200, 200, 200, 200, 200, 200, 200,
		200, 240, 240, 240, 240, 240, 240, 240, 240, 240,
		240, 240, 240, 240, 240, 240, 240, 240, 240, 240,
		240, 240, 240, 240, 240, 240, 240, 240, 240, 240,
		240, 240, 240, 240, 240, 240, 240, 240, 240, 240,
		240, 240, 240, 240, 240, 240, 240, 240, 240, 240,
		240, 300, 300, 300, 300, 300, 300, 300, 300, 300,
		300, 300, 300, 300, 300, 300, 300, 300, 300, 300,
		300, 300, 300, 300, 300, 300, 300, 300, 300, 300,
		300, 300, 300, 300, 300, 300, 300, 300, 300, 300,
		300, 300, 300, 300, 300, 300, 300, 300, 300, 300,
		300, 300, 300, 300, 300, 300, 300, 300, 300, 300,
		300, 300, 300, 300, 300, 300, 300, 300, 300, 300,
		300, 300, 300, 300, 300, 300, 300, 300, 300, 300,
		300, 400, 400, 400, 400, 400, 400, 400, 400, 400,
		400, 400, 400, 400, 400, 400, 400, 400, 400, 400,
		400, 400, 400, 400, 400, 400, 400, 400, 400, 400,
		400, 400, 400, 400, 400, 400, 400, 400, 400, 400,
		400, 400, 400, 400, 400, 400, 400, 400, 400, 400,
		400, 400, 400, 400, 400, 400, 400, 400, 400, 400,
		400, 400, 400, 400, 400, 400, 400, 400, 400, 400,
		400, 400, 400, 400, 400, 400, 400, 400, 400, 400,
		400, 400, 400, 400, 400, 400, 400, 400, 400, 400,
		400, 400, 400, 400, 400, 400, 400, 400, 400, 400,
		400, 500, 500, 500, 500, 500, 500, 500, 500, 500,
		500, 500, 500, 500, 500, 500, 500, 500, 500, 500,
		500, 500, 500, 500, 500, 500, 500, 500, 500, 500,
		500, 500, 500, 500, 500, 500, 500, 500, 500, 500,
		500, 500, 500, 500, 500, 500, 500, 500, 500, 500,
		500, 500, 500, 500, 500, 500, 500, 500, 500, 500,
		500, 500
	};

	public PlanetGrid(EGridType _type, int _seg, Quaternion _rot)
	{
		type = _type;
		segment = _seg;
		rotation = _rot;
	}

	public Vector3 SnapTo(Vector3 pos)
	{
		pos.Normalize();
		float num = Mathf.Asin(pos.y);
		float num2 = Mathf.Atan2(pos.x, 0f - pos.z);
		float num3 = num / (MathF.PI * 2f) * (float)segment;
		float num4 = DetermineLongitudeSegmentCount(Mathf.FloorToInt(Mathf.Max(0f, Mathf.Abs(num3) - 0.1f)), segment);
		float num5 = num2 / (MathF.PI * 2f) * num4;
		num3 = Mathf.Round(num3 * 5f) / 5f;
		num5 = Mathf.Round(num5 * 5f) / 5f;
		float f = num3 / (float)segment * (MathF.PI * 2f);
		num2 = num5 / num4 * (MathF.PI * 2f);
		float y = Mathf.Sin(f);
		float num6 = Mathf.Cos(f);
		float num7 = Mathf.Sin(num2);
		float num8 = Mathf.Cos(num2);
		return new Vector3(num6 * num7, y, num6 * (0f - num8));
	}

	public Vector3 SnapInCurrentSeg(Vector3 pos)
	{
		pos.Normalize();
		float num = Mathf.Asin(pos.y);
		float num2 = Mathf.Atan2(pos.x, 0f - pos.z);
		float num3 = num / (MathF.PI * 2f) * (float)segment;
		num3 = ((num3 > 0f) ? ((float)(int)(num3 * 5f + 0.999f) / 5f) : ((float)(int)(num3 * 5f - 0.999f) / 5f));
		float num4 = DetermineLongitudeSegmentCount(Mathf.FloorToInt(Mathf.Max(0f, Mathf.Abs(num3) - 0.1f)), segment);
		float num5 = num2 / (MathF.PI * 2f) * num4;
		num5 = Mathf.Round(num5 * 5f) / 5f;
		float f = num3 / (float)segment * (MathF.PI * 2f);
		num2 = num5 / num4 * (MathF.PI * 2f);
		float y = Mathf.Sin(f);
		float num6 = Mathf.Cos(f);
		float num7 = Mathf.Sin(num2);
		float num8 = Mathf.Cos(num2);
		return new Vector3(num6 * num7, y, num6 * (0f - num8));
	}

	public Vector3 SnapTo(Vector3 pos, int gridSize)
	{
		pos.Normalize();
		float num = Mathf.Asin(pos.y);
		float num2 = Mathf.Atan2(pos.x, 0f - pos.z);
		float num3 = num / (MathF.PI * 2f) * (float)segment;
		float num4 = DetermineLongitudeSegmentCount(Mathf.FloorToInt(Mathf.Max(0f, Mathf.Abs(num3) - 0.1f)), segment);
		float num5 = num2 / (MathF.PI * 2f) * num4;
		num3 = Mathf.Round(num3 * 5f / (float)gridSize) * (float)gridSize / 5f;
		num5 = Mathf.Round(num5 * 5f / (float)gridSize) * (float)gridSize / 5f;
		float f = num3 / (float)segment * (MathF.PI * 2f);
		num2 = num5 / num4 * (MathF.PI * 2f);
		float y = Mathf.Sin(f);
		float num6 = Mathf.Cos(f);
		float num7 = Mathf.Sin(num2);
		float num8 = Mathf.Cos(num2);
		return new Vector3(num6 * num7, y, num6 * (0f - num8));
	}

	public Vector3 SnapTo(float longitude_rad, float latitude_rad)
	{
		float num = latitude_rad / (MathF.PI * 2f) * (float)segment;
		float num2 = DetermineLongitudeSegmentCount(Mathf.FloorToInt(Mathf.Max(0f, Mathf.Abs(num) - 0.1f)), segment);
		float num3 = longitude_rad / (MathF.PI * 2f) * num2;
		num = Mathf.Round(num * 5f) / 5f;
		float num4 = Mathf.Round(num3 * 5f) / 5f;
		latitude_rad = num / (float)segment * (MathF.PI * 2f);
		longitude_rad = num4 / num2 * (MathF.PI * 2f);
		float y = Mathf.Sin(latitude_rad);
		float num5 = Mathf.Cos(latitude_rad);
		float num6 = Mathf.Sin(longitude_rad);
		float num7 = Mathf.Cos(longitude_rad);
		return new Vector3(num5 * num6, y, num5 * (0f - num7));
	}

	public int ReformSnapTo(Vector3 pos, int reformSize, int reformType, int reformColor, Vector3[] reformPoints, int[] reformIndices, PlatformSystem platform, out Vector3 reformCenter)
	{
		pos.Normalize();
		float num = Mathf.Asin(pos.y);
		float num2 = Mathf.Atan2(pos.x, 0f - pos.z);
		float num3 = num / (MathF.PI * 2f) * (float)segment;
		int latitudeIndex = Mathf.FloorToInt(Mathf.Abs(num3));
		int num4 = DetermineLongitudeSegmentCount(latitudeIndex, segment);
		float num5 = num4;
		float num6 = num2 / (MathF.PI * 2f) * num5;
		float num7 = Mathf.Round(num3 * 10f);
		float num8 = Mathf.Round(num6 * 10f);
		float num9 = Mathf.Abs(num7);
		float num10 = Mathf.Abs(num8);
		int num11 = reformSize % 2;
		if (num9 % 2f != (float)num11)
		{
			num3 = Mathf.Abs(num3);
			num9 = Mathf.FloorToInt(num3 * 10f);
			if (num9 % 2f != (float)num11)
			{
				num9 += 1f;
			}
		}
		num9 = ((num7 >= 0f) ? num9 : (0f - num9));
		if (num10 % 2f != (float)num11)
		{
			num6 = Mathf.Abs(num6);
			num10 = Mathf.FloorToInt(num6 * 10f);
			if (num10 % 2f != (float)num11)
			{
				num10 += 1f;
			}
		}
		num10 = ((num8 >= 0f) ? num10 : (0f - num10));
		float f = num9 / 10f / (float)segment * (MathF.PI * 2f);
		num2 = num10 / 10f / num5 * (MathF.PI * 2f);
		float y = Mathf.Sin(f);
		float num12 = Mathf.Cos(f);
		float num13 = Mathf.Sin(num2);
		float num14 = Mathf.Cos(num2);
		reformCenter = new Vector3(num12 * num13, y, num12 * (0f - num14));
		int num15 = 1 - reformSize;
		int num16 = 1 - reformSize;
		int num17 = 0;
		int num18 = 0;
		float num19 = platform.latitudeCount / 10;
		for (int i = 0; i < reformSize * reformSize; i++)
		{
			num18++;
			num3 = (num9 + (float)num15) / 10f;
			num6 = (num10 + (float)num16) / 10f;
			num16 += 2;
			if (num18 % reformSize == 0)
			{
				num16 = 1 - reformSize;
				num15 += 2;
			}
			if (num3 >= num19 || num3 <= 0f - num19)
			{
				reformIndices[i] = -1;
				continue;
			}
			latitudeIndex = Mathf.FloorToInt(Mathf.Abs(num3));
			if (num4 != DetermineLongitudeSegmentCount(latitudeIndex, segment))
			{
				reformIndices[i] = -1;
				continue;
			}
			int index = (reformIndices[i] = platform.GetReformIndexForSegment(num3, num6));
			int reformType2 = platform.GetReformType(index);
			int reformColor2 = platform.GetReformColor(index);
			if (!platform.IsTerrainReformed(reformType2) && (reformType2 != reformType || reformColor2 != reformColor))
			{
				float f2 = num3 / (float)segment * (MathF.PI * 2f);
				num2 = num6 / num5 * (MathF.PI * 2f);
				y = Mathf.Sin(f2);
				num12 = Mathf.Cos(f2);
				num13 = Mathf.Sin(num2);
				num14 = Mathf.Cos(num2);
				reformPoints[num17] = new Vector3(num12 * num13, y, num12 * (0f - num14));
				num17++;
			}
		}
		return num17;
	}

	public int ReformSnapTo_AlongThePointLatitude(Vector3 pos, int reformSize, int reformType, int reformColor, Vector3[] reformPoints, int[] reformIndices, PlatformSystem platform, Vector3 alongPoint, out Vector3 reformCenter)
	{
		pos.Normalize();
		alongPoint.Normalize();
		float num = Mathf.Asin(alongPoint.y);
		float num2 = Mathf.Atan2(pos.x, 0f - pos.z);
		float num3 = num / (MathF.PI * 2f) * (float)segment;
		int latitudeIndex = Mathf.FloorToInt(Mathf.Abs(num3));
		int num4 = DetermineLongitudeSegmentCount(latitudeIndex, segment);
		float num5 = num4;
		float num6 = num2 / (MathF.PI * 2f) * num5;
		float num7 = Mathf.Round(num3 * 10f);
		float num8 = Mathf.Round(num6 * 10f);
		float num9 = Mathf.Abs(num7);
		float num10 = Mathf.Abs(num8);
		int num11 = reformSize % 2;
		if (num9 % 2f != (float)num11)
		{
			num3 = Mathf.Abs(num3);
			num9 = Mathf.FloorToInt(num3 * 10f);
			if (num9 % 2f != (float)num11)
			{
				num9 += 1f;
			}
		}
		num9 = ((num7 >= 0f) ? num9 : (0f - num9));
		if (num10 % 2f != (float)num11)
		{
			num6 = Mathf.Abs(num6);
			num10 = Mathf.FloorToInt(num6 * 10f);
			if (num10 % 2f != (float)num11)
			{
				num10 += 1f;
			}
		}
		num10 = ((num8 >= 0f) ? num10 : (0f - num10));
		float f = num9 / 10f / (float)segment * (MathF.PI * 2f);
		num2 = num10 / 10f / num5 * (MathF.PI * 2f);
		float y = Mathf.Sin(f);
		float num12 = Mathf.Cos(f);
		float num13 = Mathf.Sin(num2);
		float num14 = Mathf.Cos(num2);
		reformCenter = new Vector3(num12 * num13, y, num12 * (0f - num14));
		int num15 = 1 - reformSize;
		int num16 = 1 - reformSize;
		int num17 = 0;
		int num18 = 0;
		float num19 = platform.latitudeCount / 10;
		for (int i = 0; i < reformSize * reformSize; i++)
		{
			num18++;
			num3 = (num9 + (float)num15) / 10f;
			num6 = (num10 + (float)num16) / 10f;
			num16 += 2;
			if (num18 % reformSize == 0)
			{
				num16 = 1 - reformSize;
				num15 += 2;
			}
			if (num3 >= num19 || num3 <= 0f - num19)
			{
				reformIndices[i] = -1;
				continue;
			}
			latitudeIndex = Mathf.FloorToInt(Mathf.Abs(num3));
			if (num4 != DetermineLongitudeSegmentCount(latitudeIndex, segment))
			{
				reformIndices[i] = -1;
				continue;
			}
			int index = (reformIndices[i] = platform.GetReformIndexForSegment(num3, num6));
			int reformType2 = platform.GetReformType(index);
			int reformColor2 = platform.GetReformColor(index);
			if (!platform.IsTerrainReformed(reformType2) && (reformType2 != reformType || reformColor2 != reformColor))
			{
				float f2 = num3 / (float)segment * (MathF.PI * 2f);
				num2 = num6 / num5 * (MathF.PI * 2f);
				y = Mathf.Sin(f2);
				num12 = Mathf.Cos(f2);
				num13 = Mathf.Sin(num2);
				num14 = Mathf.Cos(num2);
				reformPoints[num17] = new Vector3(num12 * num13, y, num12 * (0f - num14));
				num17++;
			}
		}
		return num17;
	}

	public int ReformSnapTo_AlongThePointLongitude(Vector3 pos, int reformSize, int reformType, int reformColor, Vector3[] reformPoints, int[] reformIndices, PlatformSystem platform, Vector3 alongPoint, out Vector3 reformCenter)
	{
		pos.Normalize();
		alongPoint.Normalize();
		float num = Mathf.Atan2(pos.x, 0f - pos.z);
		float num2 = Mathf.Atan2(alongPoint.x, 0f - alongPoint.z);
		float num3 = Mathf.Asin(pos.y);
		float num4 = num - num2;
		if (num4 > MathF.PI)
		{
			num4 -= MathF.PI * 2f;
		}
		else if (num4 < -MathF.PI)
		{
			num4 += MathF.PI * 2f;
		}
		float num5 = ((Mathf.Abs(num4) > MathF.PI / 2f) ? Mathf.Atan2(0f - alongPoint.x, alongPoint.z) : num2);
		float num6 = num3 / (MathF.PI * 2f) * (float)segment;
		int latitudeIndex = Mathf.FloorToInt(Mathf.Abs(num6));
		int num7 = DetermineLongitudeSegmentCount(latitudeIndex, segment);
		float num8 = num7;
		float num9 = num5 / (MathF.PI * 2f) * num8;
		float num10 = Mathf.Round(num6 * 10f);
		float num11 = Mathf.Round(num9 * 10f);
		float num12 = Mathf.Abs(num10);
		float num13 = Mathf.Abs(num11);
		int num14 = reformSize % 2;
		if (num12 % 2f != (float)num14)
		{
			num6 = Mathf.Abs(num6);
			num12 = Mathf.FloorToInt(num6 * 10f);
			if (num12 % 2f != (float)num14)
			{
				num12 += 1f;
			}
		}
		num12 = ((num10 >= 0f) ? num12 : (0f - num12));
		if (num13 % 2f != (float)num14)
		{
			num9 = Mathf.Abs(num9);
			num13 = Mathf.FloorToInt(num9 * 10f);
			if (num13 % 2f != (float)num14)
			{
				num13 += 1f;
			}
		}
		num13 = ((num11 >= 0f) ? num13 : (0f - num13));
		num3 = num12 / 10f / (float)segment * (MathF.PI * 2f);
		num5 = num13 / 10f / num8 * (MathF.PI * 2f);
		float y = Mathf.Sin(num3);
		float num15 = Mathf.Cos(num3);
		float num16 = Mathf.Sin(num5);
		float num17 = Mathf.Cos(num5);
		reformCenter = new Vector3(num15 * num16, y, num15 * (0f - num17));
		int num18 = 1 - reformSize;
		int num19 = 1 - reformSize;
		int num20 = 0;
		int num21 = 0;
		float num22 = platform.latitudeCount / 10;
		for (int i = 0; i < reformSize * reformSize; i++)
		{
			num21++;
			num6 = (num12 + (float)num18) / 10f;
			num9 = (num13 + (float)num19) / 10f;
			num19 += 2;
			if (num21 % reformSize == 0)
			{
				num19 = 1 - reformSize;
				num18 += 2;
			}
			if (num6 >= num22 || num6 <= 0f - num22)
			{
				reformIndices[i] = -1;
				continue;
			}
			latitudeIndex = Mathf.FloorToInt(Mathf.Abs(num6));
			if (num7 != DetermineLongitudeSegmentCount(latitudeIndex, segment))
			{
				reformIndices[i] = -1;
				continue;
			}
			int index = (reformIndices[i] = platform.GetReformIndexForSegment(num6, num9));
			int reformType2 = platform.GetReformType(index);
			int reformColor2 = platform.GetReformColor(index);
			if (!platform.IsTerrainReformed(reformType2) && (reformType2 != reformType || reformColor2 != reformColor))
			{
				num3 = num6 / (float)segment * (MathF.PI * 2f);
				num5 = num9 / num8 * (MathF.PI * 2f);
				y = Mathf.Sin(num3);
				num15 = Mathf.Cos(num3);
				num16 = Mathf.Sin(num5);
				num17 = Mathf.Cos(num5);
				reformPoints[num20] = new Vector3(num15 * num16, y, num15 * (0f - num17));
				num20++;
			}
		}
		return num20;
	}

	public Vector3 ReformCenterSnapTo(Vector3 pos, int reformSize)
	{
		pos.Normalize();
		float num = Mathf.Asin(pos.y);
		float num2 = Mathf.Atan2(pos.x, 0f - pos.z);
		float num3 = num / (MathF.PI * 2f) * (float)segment;
		float num4 = DetermineLongitudeSegmentCount(Mathf.FloorToInt(Mathf.Abs(num3)), segment);
		float num5 = num2 / (MathF.PI * 2f) * num4;
		float num6 = Mathf.Round(num3 * 10f);
		float num7 = Mathf.Round(num5 * 10f);
		float num8 = Mathf.Abs(num6);
		float num9 = Mathf.Abs(num7);
		int num10 = reformSize % 2;
		if (num8 % 2f != (float)num10)
		{
			num3 = Mathf.Abs(num3);
			num8 = Mathf.FloorToInt(num3 * 10f);
			if (num8 % 2f != (float)num10)
			{
				num8 += 1f;
			}
		}
		num8 = ((num6 >= 0f) ? num8 : (0f - num8));
		if (num9 % 2f != (float)num10)
		{
			num5 = Mathf.Abs(num5);
			num9 = Mathf.FloorToInt(num5 * 10f);
			if (num9 % 2f != (float)num10)
			{
				num9 += 1f;
			}
		}
		num9 = ((num7 >= 0f) ? num9 : (0f - num9));
		float f = num8 / 10f / (float)segment * (MathF.PI * 2f);
		num2 = num9 / 10f / num4 * (MathF.PI * 2f);
		float y = Mathf.Sin(f);
		float num11 = Mathf.Cos(f);
		float num12 = Mathf.Sin(num2);
		float num13 = Mathf.Cos(num2);
		return new Vector3(num11 * num12, y, num11 * (0f - num13));
	}

	public Vector3 ReformCenterSnapTo_AlongThePointLatitude(Vector3 pos, int reformSize, Vector3 alongPoint)
	{
		pos.Normalize();
		alongPoint.Normalize();
		float num = Mathf.Asin(alongPoint.y);
		float num2 = Mathf.Atan2(pos.x, 0f - pos.z);
		float num3 = num / (MathF.PI * 2f) * (float)segment;
		float num4 = DetermineLongitudeSegmentCount(Mathf.FloorToInt(Mathf.Abs(num3)), segment);
		float num5 = num2 / (MathF.PI * 2f) * num4;
		float num6 = Mathf.Round(num3 * 10f);
		float num7 = Mathf.Round(num5 * 10f);
		float num8 = Mathf.Abs(num6);
		float num9 = Mathf.Abs(num7);
		int num10 = reformSize % 2;
		if (num8 % 2f != (float)num10)
		{
			num3 = Mathf.Abs(num3);
			num8 = Mathf.FloorToInt(num3 * 10f);
			if (num8 % 2f != (float)num10)
			{
				num8 += 1f;
			}
		}
		num8 = ((num6 >= 0f) ? num8 : (0f - num8));
		if (num9 % 2f != (float)num10)
		{
			num5 = Mathf.Abs(num5);
			num9 = Mathf.FloorToInt(num5 * 10f);
			if (num9 % 2f != (float)num10)
			{
				num9 += 1f;
			}
		}
		num9 = ((num7 >= 0f) ? num9 : (0f - num9));
		float f = num8 / 10f / (float)segment * (MathF.PI * 2f);
		num2 = num9 / 10f / num4 * (MathF.PI * 2f);
		float y = Mathf.Sin(f);
		float num11 = Mathf.Cos(f);
		float num12 = Mathf.Sin(num2);
		float num13 = Mathf.Cos(num2);
		return new Vector3(num11 * num12, y, num11 * (0f - num13));
	}

	public Vector3 ReformCenterSnapTo_AlongThePointLongitude(Vector3 pos, int reformSize, Vector3 alongPoint)
	{
		pos.Normalize();
		alongPoint.Normalize();
		float num = Mathf.Atan2(pos.x, 0f - pos.z);
		float num2 = Mathf.Atan2(alongPoint.x, 0f - alongPoint.z);
		float num3 = Mathf.Asin(pos.y);
		float num4 = num - num2;
		if (num4 > MathF.PI)
		{
			num4 -= MathF.PI * 2f;
		}
		else if (num4 < -MathF.PI)
		{
			num4 += MathF.PI * 2f;
		}
		float num5 = ((Mathf.Abs(num4) > MathF.PI / 2f) ? Mathf.Atan2(0f - alongPoint.x, alongPoint.z) : num2);
		float num6 = num3 / (MathF.PI * 2f) * (float)segment;
		float num7 = DetermineLongitudeSegmentCount(Mathf.FloorToInt(Mathf.Abs(num6)), segment);
		float num8 = num5 / (MathF.PI * 2f) * num7;
		float num9 = Mathf.Round(num6 * 10f);
		float num10 = Mathf.Round(num8 * 10f);
		float num11 = Mathf.Abs(num9);
		float num12 = Mathf.Abs(num10);
		int num13 = reformSize % 2;
		if (num11 % 2f != (float)num13)
		{
			num6 = Mathf.Abs(num6);
			num11 = Mathf.FloorToInt(num6 * 10f);
			if (num11 % 2f != (float)num13)
			{
				num11 += 1f;
			}
		}
		num11 = ((num9 >= 0f) ? num11 : (0f - num11));
		if (num12 % 2f != (float)num13)
		{
			num8 = Mathf.Abs(num8);
			num12 = Mathf.FloorToInt(num8 * 10f);
			if (num12 % 2f != (float)num13)
			{
				num12 += 1f;
			}
		}
		num12 = ((num10 >= 0f) ? num12 : (0f - num12));
		num3 = num11 / 10f / (float)segment * (MathF.PI * 2f);
		num5 = num12 / 10f / num7 * (MathF.PI * 2f);
		float y = Mathf.Sin(num3);
		float num14 = Mathf.Cos(num3);
		float num15 = Mathf.Sin(num5);
		float num16 = Mathf.Cos(num5);
		return new Vector3(num14 * num15, y, num14 * (0f - num16));
	}

	public int ReformSnapToExceptDisableCircle(Vector3 pos, int reformSize, int reformType, int reformColor, Vector3 disableCenter, float disableSqrRadius, Vector3[] reformPoints, int[] reformIndices, PlatformSystem platform, out Vector3 reformCenter)
	{
		pos.Normalize();
		float num = Mathf.Asin(pos.y);
		float num2 = Mathf.Atan2(pos.x, 0f - pos.z);
		float num3 = num / (MathF.PI * 2f) * (float)segment;
		int latitudeIndex = Mathf.FloorToInt(Mathf.Abs(num3));
		int num4 = DetermineLongitudeSegmentCount(latitudeIndex, segment);
		float num5 = num4;
		float num6 = num2 / (MathF.PI * 2f) * num5;
		float num7 = Mathf.Round(num3 * 10f);
		float num8 = Mathf.Round(num6 * 10f);
		float num9 = Mathf.Abs(num7);
		float num10 = Mathf.Abs(num8);
		int num11 = reformSize % 2;
		if (num9 % 2f != (float)num11)
		{
			num3 = Mathf.Abs(num3);
			num9 = Mathf.FloorToInt(num3 * 10f);
			if (num9 % 2f != (float)num11)
			{
				num9 += 1f;
			}
		}
		num9 = ((num7 >= 0f) ? num9 : (0f - num9));
		if (num10 % 2f != (float)num11)
		{
			num6 = Mathf.Abs(num6);
			num10 = Mathf.FloorToInt(num6 * 10f);
			if (num10 % 2f != (float)num11)
			{
				num10 += 1f;
			}
		}
		num10 = ((num8 >= 0f) ? num10 : (0f - num10));
		float f = num9 / 10f / (float)segment * (MathF.PI * 2f);
		num2 = num10 / 10f / num5 * (MathF.PI * 2f);
		float y = Mathf.Sin(f);
		float num12 = Mathf.Cos(f);
		float num13 = Mathf.Sin(num2);
		float num14 = Mathf.Cos(num2);
		reformCenter = new Vector3(num12 * num13, y, num12 * (0f - num14));
		int num15 = 1 - reformSize;
		int num16 = 1 - reformSize;
		int num17 = 0;
		int num18 = 0;
		float num19 = platform.latitudeCount / 10;
		float realRadius = platform.factory.planet.realRadius;
		for (int i = 0; i < reformSize * reformSize; i++)
		{
			num18++;
			num3 = (num9 + (float)num15) / 10f;
			num6 = (num10 + (float)num16) / 10f;
			num16 += 2;
			if (num18 % reformSize == 0)
			{
				num16 = 1 - reformSize;
				num15 += 2;
			}
			if (num3 >= num19 || num3 <= 0f - num19)
			{
				reformIndices[i] = -1;
				continue;
			}
			latitudeIndex = Mathf.FloorToInt(Mathf.Abs(num3));
			if (num4 != DetermineLongitudeSegmentCount(latitudeIndex, segment))
			{
				reformIndices[i] = -1;
				continue;
			}
			int index = (reformIndices[i] = platform.GetReformIndexForSegment(num3, num6));
			int reformType2 = platform.GetReformType(index);
			int reformColor2 = platform.GetReformColor(index);
			if (!platform.IsTerrainReformed(reformType2) && (reformType2 != reformType || reformColor2 != reformColor))
			{
				float f2 = num3 / (float)segment * (MathF.PI * 2f);
				num2 = num6 / num5 * (MathF.PI * 2f);
				y = Mathf.Sin(f2);
				num12 = Mathf.Cos(f2);
				num13 = Mathf.Sin(num2);
				num14 = Mathf.Cos(num2);
				Vector3 vector = new Vector3(num12 * num13, y, num12 * (0f - num14));
				if ((vector * realRadius - disableCenter).sqrMagnitude < disableSqrRadius)
				{
					reformIndices[i] = -1;
					continue;
				}
				reformPoints[num17] = vector;
				num17++;
			}
		}
		return num17;
	}

	public int ReformSnapToExceptCircle_AlongLatitude(Vector3 pos, int reformSize, int reformType, int reformColor, Vector3 disableCenter, float disableSqrRadius, Vector3[] reformPoints, int[] reformIndices, PlatformSystem platform, Vector3 alongPoint, out Vector3 reformCenter)
	{
		pos.Normalize();
		alongPoint.Normalize();
		float num = Mathf.Asin(alongPoint.y);
		float num2 = Mathf.Atan2(pos.x, 0f - pos.z);
		float num3 = num / (MathF.PI * 2f) * (float)segment;
		int latitudeIndex = Mathf.FloorToInt(Mathf.Abs(num3));
		int num4 = DetermineLongitudeSegmentCount(latitudeIndex, segment);
		float num5 = num4;
		float num6 = num2 / (MathF.PI * 2f) * num5;
		float num7 = Mathf.Round(num3 * 10f);
		float num8 = Mathf.Round(num6 * 10f);
		float num9 = Mathf.Abs(num7);
		float num10 = Mathf.Abs(num8);
		int num11 = reformSize % 2;
		if (num9 % 2f != (float)num11)
		{
			num3 = Mathf.Abs(num3);
			num9 = Mathf.FloorToInt(num3 * 10f);
			if (num9 % 2f != (float)num11)
			{
				num9 += 1f;
			}
		}
		num9 = ((num7 >= 0f) ? num9 : (0f - num9));
		if (num10 % 2f != (float)num11)
		{
			num6 = Mathf.Abs(num6);
			num10 = Mathf.FloorToInt(num6 * 10f);
			if (num10 % 2f != (float)num11)
			{
				num10 += 1f;
			}
		}
		num10 = ((num8 >= 0f) ? num10 : (0f - num10));
		float f = num9 / 10f / (float)segment * (MathF.PI * 2f);
		num2 = num10 / 10f / num5 * (MathF.PI * 2f);
		float y = Mathf.Sin(f);
		float num12 = Mathf.Cos(f);
		float num13 = Mathf.Sin(num2);
		float num14 = Mathf.Cos(num2);
		reformCenter = new Vector3(num12 * num13, y, num12 * (0f - num14));
		int num15 = 1 - reformSize;
		int num16 = 1 - reformSize;
		int num17 = 0;
		int num18 = 0;
		float num19 = platform.latitudeCount / 10;
		float realRadius = platform.factory.planet.realRadius;
		for (int i = 0; i < reformSize * reformSize; i++)
		{
			num18++;
			num3 = (num9 + (float)num15) / 10f;
			num6 = (num10 + (float)num16) / 10f;
			num16 += 2;
			if (num18 % reformSize == 0)
			{
				num16 = 1 - reformSize;
				num15 += 2;
			}
			if (num3 >= num19 || num3 <= 0f - num19)
			{
				reformIndices[i] = -1;
				continue;
			}
			latitudeIndex = Mathf.FloorToInt(Mathf.Abs(num3));
			if (num4 != DetermineLongitudeSegmentCount(latitudeIndex, segment))
			{
				reformIndices[i] = -1;
				continue;
			}
			int index = (reformIndices[i] = platform.GetReformIndexForSegment(num3, num6));
			int reformType2 = platform.GetReformType(index);
			int reformColor2 = platform.GetReformColor(index);
			if (!platform.IsTerrainReformed(reformType2) && (reformType2 != reformType || reformColor2 != reformColor))
			{
				float f2 = num3 / (float)segment * (MathF.PI * 2f);
				num2 = num6 / num5 * (MathF.PI * 2f);
				y = Mathf.Sin(f2);
				num12 = Mathf.Cos(f2);
				num13 = Mathf.Sin(num2);
				num14 = Mathf.Cos(num2);
				Vector3 vector = new Vector3(num12 * num13, y, num12 * (0f - num14));
				if ((vector * realRadius - disableCenter).sqrMagnitude < disableSqrRadius)
				{
					reformIndices[i] = -1;
					continue;
				}
				reformPoints[num17] = vector;
				num17++;
			}
		}
		return num17;
	}

	public int ReformSnapToExceptCircle_AlongLongitude(Vector3 pos, int reformSize, int reformType, int reformColor, Vector3 disableCenter, float disableSqrRadius, Vector3[] reformPoints, int[] reformIndices, PlatformSystem platform, Vector3 alongPoint, out Vector3 reformCenter)
	{
		pos.Normalize();
		alongPoint.Normalize();
		float num = Mathf.Atan2(pos.x, 0f - pos.z);
		float num2 = Mathf.Atan2(alongPoint.x, 0f - alongPoint.z);
		float num3 = Mathf.Asin(pos.y);
		float num4 = num - num2;
		if (num4 > MathF.PI)
		{
			num4 -= MathF.PI * 2f;
		}
		else if (num4 < -MathF.PI)
		{
			num4 += MathF.PI * 2f;
		}
		float num5 = ((Mathf.Abs(num4) > MathF.PI / 2f) ? Mathf.Atan2(0f - alongPoint.x, alongPoint.z) : num2);
		float num6 = num3 / (MathF.PI * 2f) * (float)segment;
		int latitudeIndex = Mathf.FloorToInt(Mathf.Abs(num6));
		int num7 = DetermineLongitudeSegmentCount(latitudeIndex, segment);
		float num8 = num7;
		float num9 = num5 / (MathF.PI * 2f) * num8;
		float num10 = Mathf.Round(num6 * 10f);
		float num11 = Mathf.Round(num9 * 10f);
		float num12 = Mathf.Abs(num10);
		float num13 = Mathf.Abs(num11);
		int num14 = reformSize % 2;
		if (num12 % 2f != (float)num14)
		{
			num6 = Mathf.Abs(num6);
			num12 = Mathf.FloorToInt(num6 * 10f);
			if (num12 % 2f != (float)num14)
			{
				num12 += 1f;
			}
		}
		num12 = ((num10 >= 0f) ? num12 : (0f - num12));
		if (num13 % 2f != (float)num14)
		{
			num9 = Mathf.Abs(num9);
			num13 = Mathf.FloorToInt(num9 * 10f);
			if (num13 % 2f != (float)num14)
			{
				num13 += 1f;
			}
		}
		num13 = ((num11 >= 0f) ? num13 : (0f - num13));
		num3 = num12 / 10f / (float)segment * (MathF.PI * 2f);
		num5 = num13 / 10f / num8 * (MathF.PI * 2f);
		float y = Mathf.Sin(num3);
		float num15 = Mathf.Cos(num3);
		float num16 = Mathf.Sin(num5);
		float num17 = Mathf.Cos(num5);
		reformCenter = new Vector3(num15 * num16, y, num15 * (0f - num17));
		int num18 = 1 - reformSize;
		int num19 = 1 - reformSize;
		int num20 = 0;
		int num21 = 0;
		float num22 = platform.latitudeCount / 10;
		float realRadius = platform.factory.planet.realRadius;
		for (int i = 0; i < reformSize * reformSize; i++)
		{
			num21++;
			num6 = (num12 + (float)num18) / 10f;
			num9 = (num13 + (float)num19) / 10f;
			num19 += 2;
			if (num21 % reformSize == 0)
			{
				num19 = 1 - reformSize;
				num18 += 2;
			}
			if (num6 >= num22 || num6 <= 0f - num22)
			{
				reformIndices[i] = -1;
				continue;
			}
			latitudeIndex = Mathf.FloorToInt(Mathf.Abs(num6));
			if (num7 != DetermineLongitudeSegmentCount(latitudeIndex, segment))
			{
				reformIndices[i] = -1;
				continue;
			}
			int index = (reformIndices[i] = platform.GetReformIndexForSegment(num6, num9));
			int reformType2 = platform.GetReformType(index);
			int reformColor2 = platform.GetReformColor(index);
			if (!platform.IsTerrainReformed(reformType2) && (reformType2 != reformType || reformColor2 != reformColor))
			{
				num3 = num6 / (float)segment * (MathF.PI * 2f);
				num5 = num9 / num8 * (MathF.PI * 2f);
				y = Mathf.Sin(num3);
				num15 = Mathf.Cos(num3);
				num16 = Mathf.Sin(num5);
				num17 = Mathf.Cos(num5);
				Vector3 vector = new Vector3(num15 * num16, y, num15 * (0f - num17));
				if ((vector * realRadius - disableCenter).sqrMagnitude < disableSqrRadius)
				{
					reformIndices[i] = -1;
					continue;
				}
				reformPoints[num20] = vector;
				num20++;
			}
		}
		return num20;
	}

	public int ReformSnapCircle(int reformSize, int reformType, int reformColor, Vector3 center, float sqrRadius, Vector3[] reformPoints, int[] reformIndices, int[] existIndices, PlatformSystem platform)
	{
		Vector3 vector = center;
		vector.Normalize();
		float num = Mathf.Asin(vector.y);
		float num2 = Mathf.Atan2(vector.x, 0f - vector.z);
		float num3 = num / (MathF.PI * 2f) * (float)segment;
		int num4 = DetermineLongitudeSegmentCount(Mathf.FloorToInt(Mathf.Abs(num3)), segment);
		float num5 = num4;
		float num6 = num2 / (MathF.PI * 2f) * num5;
		float num7 = Mathf.Round(num3 * 10f);
		float num8 = Mathf.Round(num6 * 10f);
		float num9 = Mathf.Abs(num7);
		float num10 = Mathf.Abs(num8);
		int num11 = reformSize % 2;
		if (num9 % 2f != (float)num11)
		{
			num3 = Mathf.Abs(num3);
			num9 = Mathf.FloorToInt(num3 * 10f);
			if (num9 % 2f != (float)num11)
			{
				num9 += 1f;
			}
		}
		num9 = ((num7 >= 0f) ? num9 : (0f - num9));
		if (num10 % 2f != (float)num11)
		{
			num6 = Mathf.Abs(num6);
			num10 = Mathf.FloorToInt(num6 * 10f);
			if (num10 % 2f != (float)num11)
			{
				num10 += 1f;
			}
		}
		num10 = ((num8 >= 0f) ? num10 : (0f - num10));
		int num12 = 1 - reformSize;
		int num13 = 1 - reformSize;
		int num14 = 0;
		int num15 = 0;
		float num16 = platform.latitudeCount / 10;
		float realRadius = platform.factory.planet.realRadius;
		bool flag = existIndices != null;
		int num17 = ((existIndices != null) ? existIndices.Length : 0);
		for (int i = 0; i < reformSize * reformSize; i++)
		{
			num15++;
			num3 = (num9 + (float)num12) / 10f;
			int num18 = num13;
			num6 = (num10 + (float)num13) / 10f;
			num13 += 2;
			if (num15 % reformSize == 0)
			{
				num13 = 1 - reformSize;
				num12 += 2;
			}
			if (num3 >= num16 || num3 <= 0f - num16)
			{
				reformIndices[num14] = -1;
				continue;
			}
			int num19 = DetermineLongitudeSegmentCount(Mathf.FloorToInt(Mathf.Abs(num3)), segment);
			if (num4 != num19)
			{
				num6 = (num10 * ((float)num19 / (float)num4) + (float)num18) / 10f;
			}
			int num20 = (reformIndices[num14] = platform.GetReformIndexForSegment(num3, num6));
			int reformType2 = platform.GetReformType(num20);
			int reformColor2 = platform.GetReformColor(num20);
			if (platform.IsTerrainReformed(reformType2) || (reformType2 == reformType && reformColor2 == reformColor))
			{
				continue;
			}
			float f = num3 / (float)segment * (MathF.PI * 2f);
			num2 = num6 / (float)num19 * (MathF.PI * 2f);
			float y = Mathf.Sin(f);
			float num21 = Mathf.Cos(f);
			float num22 = Mathf.Sin(num2);
			float num23 = Mathf.Cos(num2);
			Vector3 vector2 = new Vector3(num21 * num22, y, num21 * (0f - num23));
			if ((vector2 * realRadius - center).sqrMagnitude > sqrRadius)
			{
				reformIndices[num14] = -1;
				continue;
			}
			if (flag)
			{
				bool flag2 = false;
				for (int j = 0; j < num17 && existIndices[j] != 0; j++)
				{
					if (num20 == existIndices[j])
					{
						flag2 = true;
						break;
					}
				}
				if (flag2)
				{
					reformIndices[num14] = -1;
					continue;
				}
			}
			reformPoints[num14] = vector2;
			num14++;
		}
		return num14;
	}

	public int SnapDotsNonAlloc(Vector3 begin, Vector3 end, Vector2 interval, float yaw, float planetRadius, float gap, Vector3[] snaps)
	{
		int num = snaps.Length;
		if (num <= 0)
		{
			return 0;
		}
		begin.Normalize();
		end.Normalize();
		float num2 = Mathf.Asin(begin.y);
		float num3 = Mathf.Atan2(begin.x, 0f - begin.z);
		float num4 = Mathf.Asin(end.y);
		float num5 = Mathf.Atan2(end.x, 0f - end.z);
		float num6 = (begin.x * begin.x + begin.z * begin.z) * (float)segment * (float)segment;
		float num7 = (end.x * end.x + end.z * end.z) * (float)segment * (float)segment;
		if (num6 < 1f && num7 < 1f && begin.y * end.y >= 0f)
		{
			snaps[0] = new Vector3(0f, (begin.y >= 0f) ? 1f : (-1f), 0f);
			return 1;
		}
		if (num6 < 1f && num7 < 1f)
		{
			num3 = (num5 = 0f);
			num2 = Mathf.Sign(num2) * MathF.PI * 0.5f;
			num4 = Mathf.Sign(num4) * MathF.PI * 0.5f;
		}
		else if (num6 < 1f)
		{
			num3 = num5;
			num2 = Mathf.Sign(num2) * MathF.PI * 0.5f;
		}
		else if (num7 < 1f)
		{
			num5 = num3;
			num4 = Mathf.Sign(num4) * MathF.PI * 0.5f;
		}
		float t = num5 - num3;
		float num8 = num4 - num2;
		t = Mathf.Repeat(t, MathF.PI * 2f);
		if (t > MathF.PI)
		{
			t -= MathF.PI * 2f;
		}
		num5 = num3 + t;
		float num9 = Mathf.Abs(t);
		float num10 = Mathf.Abs(num8);
		float num11 = Mathf.Cos(num2);
		float num12 = Mathf.Cos(num4);
		float num13 = ((num11 < num12) ? num11 : num12);
		bool flag = Mathf.Repeat(yaw - 45f, 180f) <= 90f;
		if (num9 * num13 * 1.2f > num10 + 0.0001f)
		{
			float num14 = (flag ? interval.y : interval.x);
			float num15 = Mathf.Atan2(num14 * 0.5f, planetRadius);
			float num16 = Mathf.Clamp01(Mathf.Cos(Mathf.Clamp(num2 + ((num2 > 0f) ? num15 : (0f - num15)), -MathF.PI / 2f, MathF.PI / 2f))) * planetRadius;
			num4 = num2;
			float num17 = num14 / num16;
			float f = num2 / (MathF.PI * 2f) * (float)segment;
			float num18 = DetermineLongitudeSegmentCount(Mathf.FloorToInt(Mathf.Max(0f, Mathf.Abs(f) - 0.1f)), segment);
			float num19 = MathF.PI * 2f / (num18 * 5f);
			num17 = Mathf.Ceil(num17 / num19) * num19;
			num17 += gap * num19;
			float num20 = num19 * 0.2f;
			int num21 = 0;
			if (num17 > num9)
			{
				snaps[num21++] = SnapTo(begin);
				return num21;
			}
			if (t > 0f)
			{
				for (float num22 = num3; num22 <= num5 + 0.0001f; num22 += num17)
				{
					snaps[num21++] = SnapTo(num22 - num20, num2);
					if (num21 == num)
					{
						return num21;
					}
				}
				return num21;
			}
			for (float num23 = num3; num23 >= num5 - 0.0001f; num23 -= num17)
			{
				snaps[num21++] = SnapTo(num23 + num20, num2);
				if (num21 == num)
				{
					return num21;
				}
			}
			return num21;
		}
		num5 = num3;
		float num24 = (flag ? interval.x : interval.y) / planetRadius;
		float num25 = MathF.PI * 2f / (float)(segment * 5);
		num24 = Mathf.Ceil(num24 / num25) * num25;
		num24 += gap * num25;
		float num26 = num25 * 0.2f;
		int num27 = 0;
		if (num24 > num10)
		{
			snaps[num27++] = SnapTo(begin);
			return num27;
		}
		if (num8 > 0f)
		{
			for (float num28 = num2; num28 <= num4 + 0.0001f; num28 += num24)
			{
				snaps[num27++] = SnapTo(num3, num28 - num26);
				if (num27 == num)
				{
					return num27;
				}
			}
			return num27;
		}
		for (float num29 = num2; num29 >= num4 - 0.0001f; num29 -= num24)
		{
			snaps[num27++] = SnapTo(num3, num29 + num26);
			if (num27 == num)
			{
				return num27;
			}
		}
		return num27;
	}

	public int SnapDotsByGridNonAlloc(Vector3 begin, Vector3 end, IntVector2 interval, float yaw, float gap, Vector3[] snaps)
	{
		int num = snaps.Length;
		if (num <= 0)
		{
			return 0;
		}
		begin.Normalize();
		end.Normalize();
		float num2 = Mathf.Asin(begin.y);
		float num3 = Mathf.Atan2(begin.x, 0f - begin.z);
		float num4 = Mathf.Asin(end.y);
		float num5 = Mathf.Atan2(end.x, 0f - end.z);
		float num6 = (begin.x * begin.x + begin.z * begin.z) * (float)segment * (float)segment;
		float num7 = (end.x * end.x + end.z * end.z) * (float)segment * (float)segment;
		if (num6 < 1f && num7 < 1f && begin.y * end.y >= 0f)
		{
			snaps[0] = new Vector3(0f, (begin.y >= 0f) ? 1f : (-1f), 0f);
			return 1;
		}
		if (num6 < 1f && num7 < 1f)
		{
			num3 = (num5 = 0f);
			num2 = Mathf.Sign(num2) * MathF.PI * 0.5f;
			num4 = Mathf.Sign(num4) * MathF.PI * 0.5f;
		}
		else if (num6 < 1f)
		{
			num3 = num5;
			num2 = Mathf.Sign(num2) * MathF.PI * 0.5f;
		}
		else if (num7 < 1f)
		{
			num5 = num3;
			num4 = Mathf.Sign(num4) * MathF.PI * 0.5f;
		}
		float t = num5 - num3;
		float num8 = num4 - num2;
		t = Mathf.Repeat(t, MathF.PI * 2f);
		if (t > MathF.PI)
		{
			t -= MathF.PI * 2f;
		}
		num5 = num3 + t;
		float num9 = Mathf.Abs(t);
		float num10 = Mathf.Abs(num8);
		float num11 = Mathf.Cos(num2);
		float num12 = Mathf.Cos(num4);
		float num13 = ((num11 < num12) ? num11 : num12);
		bool flag = Mathf.Repeat(yaw - 45f, 180f) <= 90f;
		if (num9 * num13 * 1.2f > num10 + 0.0001f)
		{
			int num14 = (flag ? interval.y : interval.x) + Mathf.FloorToInt(gap + 0.5f);
			float f = num2 / (MathF.PI * 2f) * (float)segment;
			float num15 = DetermineLongitudeSegmentCount(Mathf.FloorToInt(Mathf.Max(0f, Mathf.Abs(f) - 0.1f)), segment);
			float num16 = MathF.PI * 2f / (num15 * 5f);
			float num17 = ((num14 < 1) ? num16 : ((float)num14 * num16));
			float num18 = num16 * 0.2f;
			int num19 = 0;
			if (num17 > num9)
			{
				snaps[num19++] = SnapTo(begin);
				return num19;
			}
			if (t > 0f)
			{
				for (float num20 = num3; num20 <= num5 + 0.0001f; num20 += num17)
				{
					snaps[num19++] = SnapTo(num20 - num18, num2);
					if (num19 == num)
					{
						return num19;
					}
				}
				return num19;
			}
			for (float num21 = num3; num21 >= num5 - 0.0001f; num21 -= num17)
			{
				snaps[num19++] = SnapTo(num21 + num18, num2);
				if (num19 == num)
				{
					return num19;
				}
			}
			return num19;
		}
		int num22 = (flag ? interval.x : interval.y) + Mathf.FloorToInt(gap + 0.5f);
		float num23 = MathF.PI * 2f / (float)(segment * 5);
		float num24 = ((num22 < 1) ? num23 : ((float)num22 * num23));
		float num25 = num23 * 0.2f;
		int num26 = 0;
		if (num24 > num10)
		{
			snaps[num26++] = SnapTo(begin);
			return num26;
		}
		if (num8 > 0f)
		{
			for (float num27 = num2; num27 <= num4 + 0.0001f; num27 += num24)
			{
				snaps[num26++] = SnapTo(num3, num27 - num25);
				if (num26 == num)
				{
					return num26;
				}
			}
			return num26;
		}
		for (float num28 = num2; num28 >= num4 - 0.0001f; num28 -= num24)
		{
			snaps[num26++] = SnapTo(num3, num28 + num25);
			if (num26 == num)
			{
				return num26;
			}
		}
		return num26;
	}

	public int SnapDotsByRectNonAlloc(Vector3 begin, Vector3 end, Vector2 interval, float yaw, float planetRadius, int maxcnt, float gap, Vector3[] snaps)
	{
		if (maxcnt <= 0 || snaps.Length == 0)
		{
			return 0;
		}
		begin.Normalize();
		end.Normalize();
		float num = Mathf.Asin(begin.y);
		float num2 = Mathf.Atan2(begin.x, 0f - begin.z);
		float num3 = Mathf.Asin(end.y);
		float num4 = Mathf.Atan2(end.x, 0f - end.z);
		float num5 = (begin.x * begin.x + begin.z * begin.z) * (float)segment * (float)segment;
		float num6 = (end.x * end.x + end.z * end.z) * (float)segment * (float)segment;
		if (num5 < 1f && num6 < 1f && begin.y * end.y >= 0f)
		{
			snaps[0] = new Vector3(0f, (begin.y >= 0f) ? 1f : (-1f), 0f);
			return 1;
		}
		if (num5 < 1f && num6 < 1f)
		{
			num2 = (num4 = 0f);
			num = Mathf.Sign(num) * MathF.PI * 0.5f;
			num3 = Mathf.Sign(num3) * MathF.PI * 0.5f;
		}
		else if (num5 < 1f)
		{
			num2 = num4;
			num = Mathf.Sign(num) * MathF.PI * 0.5f;
		}
		else if (num6 < 1f)
		{
			num4 = num2;
			num3 = Mathf.Sign(num3) * MathF.PI * 0.5f;
		}
		float t = num4 - num2;
		float num7 = num3 - num;
		t = Mathf.Repeat(t, MathF.PI * 2f);
		if (t > MathF.PI)
		{
			t -= MathF.PI * 2f;
		}
		num4 = num2 + t;
		float num8 = Mathf.Abs(t);
		float num9 = Mathf.Abs(num7);
		if (tmp_snaps == null || tmp_snaps.Length < maxcnt)
		{
			tmp_snaps = new Vector3[maxcnt];
		}
		else
		{
			Array.Clear(tmp_snaps, 0, tmp_snaps.Length);
		}
		bool flag = Mathf.Repeat(yaw - 45f, 180f) <= 90f;
		float num10 = planetRadius;
		float num11 = (flag ? interval.x : interval.y) / num10;
		float num12 = MathF.PI * 2f / (float)(segment * 5);
		num11 = Mathf.Ceil(num11 / num12) * num12;
		num11 += gap * num12;
		float num13 = num12 * 0.2f;
		int num14 = 0;
		if (num11 > num9)
		{
			tmp_snaps[num14++] = SnapTo(begin);
		}
		else if (num7 > 0f)
		{
			for (float num15 = num; num15 <= num3 + 0.0001f; num15 += num11)
			{
				tmp_snaps[num14++] = SnapTo(num2, num15 - num13);
				if (num14 == maxcnt)
				{
					break;
				}
			}
		}
		else
		{
			for (float num16 = num; num16 >= num3 - 0.0001f; num16 -= num11)
			{
				tmp_snaps[num14++] = SnapTo(num2, num16 + num13);
				if (num14 == maxcnt)
				{
					break;
				}
			}
		}
		float num17 = float.MaxValue;
		for (int i = 0; i < num14; i++)
		{
			float num18 = Mathf.Asin(tmp_snaps[i].y);
			float num19 = (flag ? interval.y : interval.x);
			float num20 = Mathf.Atan2(num19 * 0.5f, planetRadius);
			num10 = Mathf.Clamp01(Mathf.Cos(Mathf.Clamp(num18 + ((num18 > 0f) ? num20 : (0f - num20)), -MathF.PI / 2f, MathF.PI / 2f))) * planetRadius;
			float f = num18 / (MathF.PI * 2f) * (float)segment;
			float num21 = DetermineLongitudeSegmentCount(Mathf.FloorToInt(Mathf.Max(0f, Mathf.Abs(f) - 0.1f)), segment);
			num12 = MathF.PI * 2f / (num21 * 5f);
			num11 = num19 / num10;
			num11 = Mathf.Ceil(num11 / num12) * num12;
			num11 += gap * num12;
			num13 = num12 * 0.2f;
			int num22 = i * maxcnt;
			int num23 = 0;
			if (num11 > num8 || (i == 0 && num5 < 1f))
			{
				snaps[num22 + num23++] = tmp_snaps[i];
				continue;
			}
			if (t > 0f)
			{
				for (float num24 = num2; num24 <= num4 + 0.0001f; num24 += num11)
				{
					snaps[num22 + num23++] = SnapTo(num24 - num13, num18);
					if (num23 == maxcnt)
					{
						if (Mathf.Abs(num24 - num2) < num17)
						{
							num17 = Mathf.Abs(num24 - num2);
						}
						break;
					}
				}
				continue;
			}
			for (float num25 = num2; num25 >= num4 - 0.0001f; num25 -= num11)
			{
				snaps[num22 + num23++] = SnapTo(num25 + num13, num18);
				if (num23 == maxcnt)
				{
					if (Mathf.Abs(num25 - num2) < num17)
					{
						num17 = Mathf.Abs(num25 - num2);
					}
					break;
				}
			}
		}
		int result = 0;
		int num26 = num14 * maxcnt;
		for (int j = 0; j < num26; j++)
		{
			if (!(snaps[j] == Vector3.zero))
			{
				float num27 = Mathf.Abs(Mathf.Atan2(snaps[j].x, 0f - snaps[j].z) - num2);
				if (num27 > MathF.PI)
				{
					num27 = MathF.PI * 2f - num27;
				}
				if (!(num27 - 0.0001f > num17))
				{
					snaps[result++] = snaps[j];
				}
			}
		}
		return result;
	}

	public int SnapDotsByGridAndRectNonAlloc(Vector3 begin, Vector3 end, IntVector2 interval, float yaw, float planetRadius, int maxcnt, float gap, Vector3[] snaps)
	{
		if (maxcnt <= 0 || snaps.Length == 0)
		{
			return 0;
		}
		begin.Normalize();
		end.Normalize();
		float num = Mathf.Asin(begin.y);
		float num2 = Mathf.Atan2(begin.x, 0f - begin.z);
		float num3 = Mathf.Asin(end.y);
		float num4 = Mathf.Atan2(end.x, 0f - end.z);
		float num5 = (begin.x * begin.x + begin.z * begin.z) * (float)segment * (float)segment;
		float num6 = (end.x * end.x + end.z * end.z) * (float)segment * (float)segment;
		if (num5 < 1f && num6 < 1f && begin.y * end.y >= 0f)
		{
			snaps[0] = new Vector3(0f, (begin.y >= 0f) ? 1f : (-1f), 0f);
			return 1;
		}
		if (num5 < 1f && num6 < 1f)
		{
			num2 = (num4 = 0f);
			num = Mathf.Sign(num) * MathF.PI * 0.5f;
			num3 = Mathf.Sign(num3) * MathF.PI * 0.5f;
		}
		else if (num5 < 1f)
		{
			num2 = num4;
			num = Mathf.Sign(num) * MathF.PI * 0.5f;
		}
		else if (num6 < 1f)
		{
			num4 = num2;
			num3 = Mathf.Sign(num3) * MathF.PI * 0.5f;
		}
		float t = num4 - num2;
		float num7 = num3 - num;
		t = Mathf.Repeat(t, MathF.PI * 2f);
		if (t > MathF.PI)
		{
			t -= MathF.PI * 2f;
		}
		num4 = num2 + t;
		float num8 = Mathf.Abs(t);
		float num9 = Mathf.Abs(num7);
		if (tmp_snaps == null || tmp_snaps.Length < maxcnt)
		{
			tmp_snaps = new Vector3[maxcnt];
		}
		else
		{
			Array.Clear(tmp_snaps, 0, tmp_snaps.Length);
		}
		bool flag = Mathf.Repeat(yaw - 45f, 180f) <= 90f;
		int num10 = (flag ? interval.x : interval.y) + Mathf.FloorToInt(gap + 0.5f);
		float num11 = MathF.PI * 2f / (float)(segment * 5);
		float num12 = ((num10 < 1) ? num11 : ((float)num10 * num11));
		float num13 = num11 * 0.2f;
		int num14 = 0;
		if (num12 > num9)
		{
			tmp_snaps[num14++] = SnapTo(begin);
		}
		else if (num7 > 0f)
		{
			for (float num15 = num; num15 <= num3 + 0.0001f; num15 += num12)
			{
				tmp_snaps[num14++] = SnapTo(num2, num15 - num13);
				if (num14 == maxcnt)
				{
					break;
				}
			}
		}
		else
		{
			for (float num16 = num; num16 >= num3 - 0.0001f; num16 -= num12)
			{
				tmp_snaps[num14++] = SnapTo(num2, num16 + num13);
				if (num14 == maxcnt)
				{
					break;
				}
			}
		}
		float num17 = float.MaxValue;
		for (int i = 0; i < num14; i++)
		{
			float num18 = Mathf.Asin(tmp_snaps[i].y);
			num10 = (flag ? interval.y : interval.x) + Mathf.FloorToInt(gap + 0.5f);
			float f = num18 / (MathF.PI * 2f) * (float)segment;
			float num19 = DetermineLongitudeSegmentCount(Mathf.FloorToInt(Mathf.Max(0f, Mathf.Abs(f) - 0.1f)), segment);
			num11 = MathF.PI * 2f / (num19 * 5f);
			num12 = ((num10 < 1) ? num11 : ((float)num10 * num11));
			num13 = num11 * 0.2f;
			int num20 = i * maxcnt;
			int num21 = 0;
			if (num12 > num8)
			{
				snaps[num20 + num21++] = tmp_snaps[i];
				continue;
			}
			if (t > 0f)
			{
				for (float num22 = num2; num22 <= num4 + 0.0001f; num22 += num12)
				{
					snaps[num20 + num21++] = SnapTo(num22 - num13, num18);
					if (num21 == maxcnt)
					{
						if (Mathf.Abs(num22 - num2) < num17)
						{
							num17 = Mathf.Abs(num22 - num2);
						}
						break;
					}
				}
				continue;
			}
			for (float num23 = num2; num23 >= num4 - 0.0001f; num23 -= num12)
			{
				snaps[num20 + num21++] = SnapTo(num23 + num13, num18);
				if (num21 == maxcnt)
				{
					if (Mathf.Abs(num23 - num2) < num17)
					{
						num17 = Mathf.Abs(num23 - num2);
					}
					break;
				}
			}
		}
		int result = 0;
		int num24 = num14 * maxcnt;
		for (int j = 0; j < num24; j++)
		{
			if (!(snaps[j] == Vector3.zero))
			{
				float num25 = Mathf.Abs(Mathf.Atan2(snaps[j].x, 0f - snaps[j].z) - num2);
				if (num25 > MathF.PI)
				{
					num25 = MathF.PI * 2f - num25;
				}
				if (!(num25 - 0.0001f > num17))
				{
					snaps[result++] = snaps[j];
				}
			}
		}
		return result;
	}

	public int SnapDotsByGratBoxNonAlloc(Vector3 begin, Vector3 end, BPGratBox gratBox, IntVector2 dotSize, bool alwaysHorz, float yaw, float planetRadius, int gap, Vector3[] snaps)
	{
		int num = snaps.Length;
		if (num <= 0)
		{
			return 0;
		}
		begin.Normalize();
		end.Normalize();
		if (Mathf.Repeat(yaw - 45f, 180f) <= 90f)
		{
			IntVector2 intVector = dotSize;
			dotSize.x = intVector.y;
			dotSize.y = intVector.x;
		}
		dotSize.x += gap;
		dotSize.y += gap;
		float num2 = Mathf.Asin(begin.y);
		float num3 = Mathf.Atan2(begin.x, 0f - begin.z);
		float num4 = Mathf.Asin(end.y);
		float num5 = Mathf.Atan2(end.x, 0f - end.z);
		float num6 = (begin.x * begin.x + begin.z * begin.z) * (float)segment * (float)segment;
		float num7 = (end.x * end.x + end.z * end.z) * (float)segment * (float)segment;
		if (num6 < 1f && num7 < 1f && begin.y * end.y >= 0f)
		{
			snaps[0] = new Vector3(0f, (begin.y >= 0f) ? 1f : (-1f), 0f);
			return 1;
		}
		if (num6 < 1f && num7 < 1f)
		{
			num3 = (num5 = 0f);
			num2 = Mathf.Sign(num2) * MathF.PI * 0.5f;
			num4 = Mathf.Sign(num4) * MathF.PI * 0.5f;
			gratBox.x = (gratBox.z = 0f);
		}
		else if (num6 < 1f)
		{
			gratBox.x = (gratBox.z = (num3 = num5));
			num2 = Mathf.Sign(num2) * MathF.PI * 0.5f;
		}
		else if (num7 < 1f)
		{
			gratBox.x = (gratBox.z = (num5 = num3));
			num4 = Mathf.Sign(num4) * MathF.PI * 0.5f;
		}
		float t = gratBox.z - gratBox.x;
		float num8 = num4 - num2;
		t = Mathf.Repeat(t, MathF.PI * 2f);
		if (t > MathF.PI)
		{
			t -= MathF.PI * 2f;
		}
		num5 = num3 + t;
		float num9 = Mathf.Abs(t);
		float num10 = Mathf.Abs(num8);
		float num11 = Mathf.Cos(num2);
		float num12 = Mathf.Cos(num4);
		float num13 = ((num11 < num12) ? num11 : num12);
		if (alwaysHorz || num9 * num13 * 1.2f > num10 + 0.0001f)
		{
			num4 = num2;
			gratBox.w = gratBox.y;
			float f = num2 / (MathF.PI * 2f) * (float)segment;
			float num14 = DetermineLongitudeSegmentCount(Mathf.FloorToInt(Mathf.Max(0f, Mathf.Abs(f) - 0.1f)), segment);
			float num15 = MathF.PI * 2f / (num14 * 5f) * (float)dotSize.x;
			int num16 = 0;
			if (num15 > num9)
			{
				snaps[num16++] = SnapTo(begin);
				return num16;
			}
			if (gratBox.z < gratBox.x - 1E-05f)
			{
				gratBox.z += MathF.PI * 2f;
			}
			double num17 = num3 - gratBox.x;
			double num18 = num3 - gratBox.z;
			if (num17 > 3.1415927410125732)
			{
				num17 -= 6.2831854820251465;
			}
			if (num17 < -3.1415927410125732)
			{
				num17 += 6.2831854820251465;
			}
			if (num17 < 0.0)
			{
				num17 = 0.0 - num17;
			}
			if (num18 > 3.1415927410125732)
			{
				num18 -= 6.2831854820251465;
			}
			if (num18 < -3.1415927410125732)
			{
				num18 += 6.2831854820251465;
			}
			if (num18 < 0.0)
			{
				num18 = 0.0 - num17;
			}
			if (num17 <= num18)
			{
				for (float num19 = gratBox.x; num19 <= gratBox.z + 0.0001f; num19 += num15)
				{
					snaps[num16++] = SnapTo(num19, num2);
					if (num16 == num)
					{
						return num16;
					}
				}
				return num16;
			}
			for (float num20 = gratBox.z; num20 >= gratBox.x - 0.0001f; num20 -= num15)
			{
				snaps[num16++] = SnapTo(num20, num2);
				if (num16 == num)
				{
					return num16;
				}
			}
			return num16;
		}
		float num21 = MathF.PI * 2f / (float)(segment * 5);
		num5 = num3;
		gratBox.x = gratBox.z;
		float num22 = num21 * (float)dotSize.y;
		int num23 = 0;
		if (num22 > num10)
		{
			snaps[num23++] = SnapTo(begin);
			return num23;
		}
		if (num8 > 0f)
		{
			for (float num24 = num2; num24 <= num4 + 0.0001f; num24 += num22)
			{
				snaps[num23++] = SnapTo(num3, num24);
				if (num23 == num)
				{
					return num23;
				}
			}
			return num23;
		}
		for (float num25 = num2; num25 >= num4 - 0.0001f; num25 -= num22)
		{
			snaps[num23++] = SnapTo(num3, num25);
			if (num23 == num)
			{
				return num23;
			}
		}
		return num23;
	}

	public int SnapLineNonAlloc(Vector3 begin, Vector3 end, int path, Vector3[] snaps, out int swerveIndex)
	{
		int num = snaps.Length - 10;
		swerveIndex = 0;
		if (num <= 0)
		{
			return 0;
		}
		begin.Normalize();
		end.Normalize();
		float num2 = Mathf.Asin(begin.y);
		float num3 = Mathf.Atan2(begin.x, 0f - begin.z);
		float num4 = Mathf.Asin(end.y);
		float num5 = Mathf.Atan2(end.x, 0f - end.z);
		float num6 = (begin.x * begin.x + begin.z * begin.z) * (float)segment * (float)segment;
		float num7 = (end.x * end.x + end.z * end.z) * (float)segment * (float)segment;
		if (num6 < 1f && num7 < 1f && begin.y * end.y >= 0f)
		{
			snaps[0] = new Vector3(0f, (begin.y >= 0f) ? 1f : (-1f), 0f);
			return 1;
		}
		if (num6 < 1f && num7 < 1f)
		{
			num3 = (num5 = 0f);
			num2 = Mathf.Sign(num2) * MathF.PI * 0.5f;
			num4 = Mathf.Sign(num4) * MathF.PI * 0.5f;
		}
		else if (num6 < 1f)
		{
			num3 = num5;
			num2 = Mathf.Sign(num2) * MathF.PI * 0.5f;
		}
		else if (num7 < 1f)
		{
			num5 = num3;
			num4 = Mathf.Sign(num4) * MathF.PI * 0.5f;
		}
		float t = num5 - num3;
		t = Mathf.Repeat(t, MathF.PI * 2f);
		if (t > MathF.PI)
		{
			t -= MathF.PI * 2f;
		}
		if (t > 2f)
		{
			t -= MathF.PI;
			num4 = ((!(num4 >= 0f)) ? (-MathF.PI - num4) : (MathF.PI - num4));
		}
		else if (t < -2f)
		{
			t += MathF.PI;
			num4 = ((!(num4 >= 0f)) ? (-MathF.PI - num4) : (MathF.PI - num4));
		}
		num5 = num3 + t;
		float f = num4 - num2;
		float num8 = MathF.PI * 2f / ((float)segment * 5f);
		int num9 = 0;
		if (path == 1)
		{
			int count = 0;
			Vector3 lastPos = Vector3.zero;
			float longitude = num3;
			float num10 = num2;
			float num11 = Mathf.Abs(Mathf.Cos(num10));
			float num12 = 0.6f * Mathf.Sign(t) * ((num11 > 0.001f) ? (num8 / num11) : (num8 / 0.001f));
			float num13 = 0.99f * Mathf.Sign(f) * num8;
			_snap_once(longitude, num10, snaps, ref count, ref lastPos);
			longitude = num3;
			while ((longitude - num5) * num12 < 0f && count < num && num9 < 20000)
			{
				_snap_once(longitude, num10, snaps, ref count, ref lastPos);
				longitude += num12;
				num9++;
			}
			_snap_once(num5, num10, snaps, ref count, ref lastPos);
			swerveIndex = count;
			num10 = num2;
			while ((num10 - num4) * num13 < 0f && count < num && num9 < 20000)
			{
				_snap_once(num5, num10, snaps, ref count, ref lastPos);
				num10 += num13;
				num9++;
			}
			_snap_once(num5, num4, snaps, ref count, ref lastPos);
			if (num9 > 19990)
			{
				Debug.LogError("SnapLineNonAlloc 遭遇死循环，已强制终止");
			}
			return count;
		}
		int count2 = 0;
		Vector3 lastPos2 = Vector3.zero;
		float longitude2 = num3;
		float latitude = num2;
		float num14 = 0.99f * Mathf.Sign(f) * num8;
		_snap_once(longitude2, latitude, snaps, ref count2, ref lastPos2);
		latitude = num2;
		while ((latitude - num4) * num14 < 0f && count2 < num && num9 < 20000)
		{
			_snap_once(longitude2, latitude, snaps, ref count2, ref lastPos2);
			latitude += num14;
			num9++;
		}
		_snap_once(longitude2, num4, snaps, ref count2, ref lastPos2);
		swerveIndex = count2;
		float num15 = Mathf.Abs(Mathf.Cos(num4));
		float num16 = 0.6f * Mathf.Sign(t) * ((num15 > 0.001f) ? (num8 / num15) : (num8 / 0.001f));
		longitude2 = num3;
		while ((longitude2 - num5) * num16 < 0f && count2 < num && num9 < 20000)
		{
			_snap_once(longitude2, num4, snaps, ref count2, ref lastPos2);
			longitude2 += num16;
			num9++;
		}
		_snap_once(num5, num4, snaps, ref count2, ref lastPos2);
		if (num9 > 19990)
		{
			Debug.LogError("SnapLineNonAlloc 遭遇死循环，已强制终止");
		}
		return count2;
	}

	private void _snap_once(float longitude, float latitude, Vector3[] snaps, ref int count, ref Vector3 lastPos)
	{
		if (count < snaps.Length)
		{
			float num = 0.7f / (float)segment * (0.7f / (float)segment);
			float num2 = latitude;
			float num3 = longitude;
			if (num2 > MathF.PI / 2f)
			{
				num2 = MathF.PI - num2;
				num3 = MathF.PI + num3;
			}
			else if (num2 < -MathF.PI / 2f)
			{
				num2 = -MathF.PI - num2;
				num3 = MathF.PI + num3;
			}
			float num4 = num2 / (MathF.PI * 2f) * (float)segment;
			float num5 = DetermineLongitudeSegmentCount(Mathf.FloorToInt(Mathf.Max(0f, Mathf.Abs(num4) - 0.1f)), segment);
			float num6 = num3 / (MathF.PI * 2f) * num5;
			num4 = Mathf.Round(num4 * 5f) / 5f;
			float num7 = Mathf.Round(num6 * 5f) / 5f;
			num2 = num4 / (float)segment * (MathF.PI * 2f);
			num3 = num7 / num5 * (MathF.PI * 2f);
			float y = Mathf.Sin(num2);
			float num8 = Mathf.Cos(num2);
			float num9 = Mathf.Sin(num3);
			float num10 = Mathf.Cos(num3);
			Vector3 vector = new Vector3(num8 * num9, y, num8 * (0f - num10));
			if ((vector - lastPos).sqrMagnitude > num)
			{
				snaps[count++] = vector;
				lastPos = vector;
			}
		}
	}

	public static int DetermineLongitudeSegmentCount(int latitudeIndex, int segment)
	{
		int num = Mathf.CeilToInt(Mathf.Abs(Mathf.Cos((float)latitudeIndex / ((float)segment / 4f) * MathF.PI * 0.5f)) * (float)segment);
		if (num < 500)
		{
			return segmentTable[num];
		}
		return (num + 49) / 100 * 100;
	}

	public float CalcSegmentsAcross(Vector3 posR, Vector3 posA, Vector3 posB)
	{
		posR.Normalize();
		posA.Normalize();
		posB.Normalize();
		float num = Mathf.Asin(posR.y);
		float f = num / (MathF.PI * 2f) * (float)segment;
		float num2 = DetermineLongitudeSegmentCount(Mathf.FloorToInt(Mathf.Max(0f, Mathf.Abs(f) - 0.1f)), segment);
		float num3 = Mathf.Max(0.0048f, Mathf.Cos(num) * MathF.PI * 2f / (num2 * 5f));
		float num4 = MathF.PI * 2f / ((float)segment * 5f);
		float num5 = Mathf.Asin(posA.y);
		float num6 = Mathf.Atan2(posA.x, 0f - posA.z);
		float num7 = Mathf.Asin(posB.y);
		float num8 = Mathf.Atan2(posB.x, 0f - posB.z);
		float num9 = Mathf.Abs(Mathf.DeltaAngle(num6 * 57.29578f, num8 * 57.29578f) * (MathF.PI / 180f));
		float num10 = Mathf.Abs(num5 - num7);
		float num11 = num10 + num9;
		float num12 = 0f;
		float num13 = 1f;
		if (num11 > 0f)
		{
			num12 = num9 / num11;
			num13 = num10 / num11;
		}
		float num14 = num3 * num12 + num4 * num13;
		return (posA - posB).magnitude / num14;
	}

	public float CalcLocalGridSize(Vector3 posR, Vector3 dir)
	{
		float f = Vector3.Dot(Vector3.Cross(posR, Vector3.up).normalized, dir);
		float magnitude = posR.magnitude;
		posR.Normalize();
		if ((double)Mathf.Abs(f) < 0.7)
		{
			return magnitude * MathF.PI * 2f / (float)(segment * 5);
		}
		float num = Mathf.Asin(posR.y);
		float f2 = num / (MathF.PI * 2f) * (float)segment;
		float num2 = DetermineLongitudeSegmentCount(Mathf.FloorToInt(Mathf.Max(0f, Mathf.Abs(f2) - 0.1f)), segment);
		float num3 = Mathf.Max(0.0031415927f, Mathf.Cos(num) * MathF.PI * 2f / (num2 * 5f));
		return magnitude * num3;
	}

	public double CalcGeodesicPathSegmentLength(VectorLF3 nbegin, VectorLF3 nend)
	{
		double num = Math.PI;
		double magnitude = (nend - nbegin).magnitude;
		double num2 = num * 2.0 / ((double)segment * 5.0);
		double num3 = magnitude;
		if (magnitude > 0.01)
		{
			num3 = Math.Acos(VectorLF3.Dot(nbegin, nend));
		}
		VectorLF3 normalized = (nend - nbegin).normalized;
		VectorLF3 normalized2 = VectorLF3.Cross(nbegin, new VectorLF3(0f, 1f, 0f)).normalized;
		VectorLF3 normalized3 = VectorLF3.Cross(nend, new VectorLF3(0f, 1f, 0f)).normalized;
		double value = VectorLF3.Dot(normalized2, normalized);
		double value2 = VectorLF3.Dot(normalized3, normalized);
		bool flag = Math.Abs(value) < 0.707 || Math.Abs(value2) < 0.707;
		double num4 = Math.Asin(nbegin.y);
		double num5 = Math.Atan2(nbegin.x, 0.0 - nbegin.z);
		double num6 = Math.Asin(nend.y);
		double num7 = Math.Atan2(nend.x, 0.0 - nend.z);
		double num8 = (nbegin.x * nbegin.x + nbegin.z * nbegin.z) * (double)segment * (double)segment;
		double num9 = (nend.x * nend.x + nend.z * nend.z) * (double)segment * (double)segment;
		if (num8 < 1.0 || num9 < 1.0)
		{
			return num2;
		}
		double num10 = num7 - num5;
		if (num10 < 0.0)
		{
			num10 += num * 2.0;
		}
		if (num10 > num)
		{
			num10 -= num * 2.0;
		}
		if (num10 > 2.0)
		{
			num10 -= 3.1415927410125732;
			num6 = ((!(num6 >= 0.0)) ? (-3.1415927410125732 - num6) : (3.1415927410125732 - num6));
		}
		else if (num10 < -2.0)
		{
			num10 += 3.1415927410125732;
			num6 = ((!(num6 >= 0.0)) ? (-3.1415927410125732 - num6) : (3.1415927410125732 - num6));
		}
		num7 = num5 + num10;
		double value3 = num6 - num4;
		if (flag)
		{
			value3 = Math.Abs(value3);
			double num11 = Math.Round(value3 / num2);
			if (num11 < 1.0)
			{
				num11 = 1.0;
			}
			double num12 = num3 / num11;
			if (num12 > num2 * 1.41421)
			{
				num12 = num2 * 1.41421;
			}
			return num12;
		}
		double value4 = num4 / (num * 2.0) * (double)segment;
		double num13 = DetermineLongitudeSegmentCount((int)Math.Max(0.0, Math.Abs(value4) - 0.1), segment) * 5;
		double value5 = num6 / (num * 2.0) * (double)segment;
		double num14 = DetermineLongitudeSegmentCount((int)Math.Max(0.0, Math.Abs(value5) - 0.1), segment) * 5;
		double num15 = (num13 + num14) / 2.0;
		num10 = Math.Abs(num10);
		double num16 = Math.Round(num10 / (2.0 * num) * num15);
		if (num16 < 1.0)
		{
			num16 = 1.0;
		}
		return num3 / num16;
	}

	public bool IsPointInGratbox(Vector3 point, Vector4 gratbox)
	{
		point.Normalize();
		Vector2 vector = new Vector2((float)Math.Atan2(point.x, 0f - point.z), (float)Math.Asin(point.y));
		if (vector.y <= gratbox.w && vector.y >= gratbox.y)
		{
			if ((double)gratbox.z > (double)gratbox.x + 1E-05)
			{
				if (vector.x <= gratbox.z && vector.x >= gratbox.x)
				{
					return true;
				}
			}
			else if ((double)gratbox.z < (double)gratbox.x - 1E-05 && (vector.x <= gratbox.z || vector.x >= gratbox.x))
			{
				return true;
			}
		}
		return false;
	}

	public Vector4 GratboxByCenterSize(Vector3 center, int size)
	{
		float num = ((size % 2 == 1) ? 0f : 0.5f);
		center.Normalize();
		float num2 = Mathf.Asin(center.y);
		float num3 = Mathf.Atan2(center.x, 0f - center.z);
		float num4 = num2 / (MathF.PI * 2f) * (float)segment;
		float num5 = DetermineLongitudeSegmentCount(Mathf.FloorToInt(Mathf.Max(0f, Mathf.Abs(num4) - 0.1f)), segment);
		float num6 = num3 / (MathF.PI * 2f) * num5;
		num4 = (Mathf.Round(num4 * 5f + num) - num) / 5f;
		float num7 = num4 - ((float)size * 0.5f + 0.05f) / 5f;
		float num8 = num4 + ((float)size * 0.5f + 0.05f) / 5f;
		float num9 = (Mathf.Round(num6 * 5f + num) - num) / 5f;
		float num10 = num9 - ((float)size * 0.5f + 0.05f) / 5f;
		float num11 = num9 + ((float)size * 0.5f + 0.05f) / 5f;
		_ = num4 / (float)segment;
		float y = num7 / (float)segment * (MathF.PI * 2f);
		float w = num8 / (float)segment * (MathF.PI * 2f);
		num3 = num9 / num5 * (MathF.PI * 2f);
		float num12 = num10 / num5 * (MathF.PI * 2f);
		float num13 = num11 / num5 * (MathF.PI * 2f);
		if (num12 < -MathF.PI)
		{
			num12 += MathF.PI * 2f;
		}
		if (num13 > MathF.PI)
		{
			num13 -= MathF.PI * 2f;
		}
		return new Vector4(num12, y, num13, w);
	}

	public static void GenSegmentTablePNG()
	{
		Texture2D texture2D = new Texture2D(512, 4, TextureFormat.ARGB32, mipChain: false);
		for (int i = 0; i < 512; i++)
		{
			float num = ((float)(segmentTable[i] / 4) + 0.05f) / 255f;
			texture2D.SetPixel(i, 0, new Color(num, num, num, 1f));
			texture2D.SetPixel(i, 1, new Color(num, num, num, 1f));
			texture2D.SetPixel(i, 2, new Color(num, num, num, 1f));
			texture2D.SetPixel(i, 3, new Color(num, num, num, 1f));
		}
		texture2D.Apply();
		FileStream fileStream = new FileStream("D:/segment-table.png", FileMode.Create);
		byte[] array = texture2D.EncodeToPNG();
		fileStream.Write(array, 0, array.Length);
		fileStream.Close();
		UnityEngine.Object.Destroy(texture2D);
	}
}
