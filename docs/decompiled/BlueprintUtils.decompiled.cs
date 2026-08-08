using System;
using System.Collections.Generic;
using UnityEngine;

public static class BlueprintUtils
{
	public const int GRID_PER_SEG = 5;

	public const float GRID_EPSILON = 0.01f;

	public const float LONGITUDE_RAD_EPSILON = 1E-05f;

	public const float LATITUDE_RAD_EPSILON = 1E-05f;

	public const float PI = MathF.PI;

	public const float HALF_PI = MathF.PI / 2f;

	public const float DOUBLE_PI = MathF.PI * 2f;

	public const float POLE_XZSQRMAG_EPSILON = 5E-07f;

	public const float POLE_LATITUDE_EPSILON = 0.0005f;

	public const float POLE_LONGITUDE_EPSILON = 0.0005f;

	public const float TROPIC_OFFSET_RAD_EPSILON = 0.001f;

	private const float DoublePi = MathF.PI * 2f;

	private static Dictionary<int, BlueprintBuilding> _tmp_building_dict;

	private static List<BPReformRect> _tmp_reform_list;

	private static uint[] _tmp_reform_open_list;

	private static byte[] _tmp_reform_data;

	private static HashSet<int> tmpIntHashSet;

	public static int _round2int(double d)
	{
		if (!(d > 0.0))
		{
			return (int)(d - 0.5);
		}
		return (int)(d + 0.5);
	}

	public static int _round2int(float d)
	{
		if (!(d > 0f))
		{
			return (int)(d - 0.5f);
		}
		return (int)(d + 0.5f);
	}

	public static float _round(float d)
	{
		return (d > 0f) ? ((int)(d + 0.5f)) : ((int)(d - 0.5f));
	}

	public static float GetLatitudeRad(Vector3 _npos)
	{
		float y = _npos.y;
		if (y > 0.9999999f)
		{
			return MathF.PI / 2f;
		}
		if (y < -0.9999999f)
		{
			return -MathF.PI / 2f;
		}
		return Mathf.Asin(y);
	}

	public static float GetLongitudeRad(Vector3 _npos)
	{
		if (_npos.x * _npos.x + _npos.z * _npos.z < 5E-07f)
		{
			return 0f;
		}
		return Mathf.Atan2(_npos.x, 0f - _npos.z);
	}

	public static void GetLongitudeLatitudeRad(Vector3 _npos, ref float _longitude, ref float _latitude)
	{
		float y = _npos.y;
		if (y > 0.9999999f)
		{
			_latitude = MathF.PI / 2f;
			return;
		}
		if (y < -0.9999999f)
		{
			_latitude = -MathF.PI / 2f;
			return;
		}
		_latitude = Mathf.Asin(y);
		_longitude = Mathf.Atan2(_npos.x, 0f - _npos.z);
	}

	public static void GetMinimumGratBox(Vector3 _npos, ref BPGratBox _gratbox)
	{
		float y = _npos.y;
		if (y > 0.9999999f)
		{
			_gratbox.y = (_gratbox.w = MathF.PI / 2f);
			_gratbox.x = (_gratbox.z = 0f);
		}
		else if (y < -0.9999999f)
		{
			_gratbox.y = (_gratbox.w = -MathF.PI / 2f);
			_gratbox.x = (_gratbox.z = 0f);
		}
		else
		{
			_gratbox.y = (_gratbox.w = Mathf.Asin(y));
			_gratbox.x = (_gratbox.z = Mathf.Atan2(_npos.x, 0f - _npos.z));
		}
	}

	public static float GetLatitudeRadPerGrid(int _segmentCnt = 200)
	{
		return MathF.PI * 2f / (float)(_segmentCnt * 5);
	}

	public static float GetSnappedLatitudeRad(Vector3 _npos, int _segmentCnt = 200)
	{
		return (float)GetSnappedLatitudeGridIdx(_npos, _segmentCnt) * GetLatitudeRadPerGrid(_segmentCnt);
	}

	public static float GetSnappedLatitudeRad(Vector3 _npos, bool _ceil, int _segmentCnt = 200)
	{
		return (float)GetSnappedLatitudeGridIdx(_npos, _ceil, _segmentCnt) * GetLatitudeRadPerGrid(_segmentCnt);
	}

	public static float GetLatitudeGridIdx(float _latitudeRad, int _segmentCnt = 200)
	{
		return _latitudeRad / GetLatitudeRadPerGrid(_segmentCnt);
	}

	public static float GetLatitudeGridIdx(Vector3 _npos, int _segmentCnt = 200)
	{
		float y = _npos.y;
		if (y > 0.9999999f)
		{
			return _segmentCnt * 5 / 4;
		}
		if (y < -0.9999999f)
		{
			return -_segmentCnt * 5 / 4;
		}
		return Mathf.Asin(y) / GetLatitudeRadPerGrid(_segmentCnt);
	}

	public static int GetSnappedLatitudeGridIdx(float _latitudeRad, int _segmentCnt = 200)
	{
		return _round2int(_latitudeRad / GetLatitudeRadPerGrid(_segmentCnt));
	}

	public static int GetSnappedLatitudeGridIdx(Vector3 _npos, int _segmentCnt = 200)
	{
		float y = _npos.y;
		if (y > 0.9999999f)
		{
			return _segmentCnt * 5 / 4;
		}
		if (y < -0.9999999f)
		{
			return -_segmentCnt * 5 / 4;
		}
		return _round2int(Mathf.Asin(y) / GetLatitudeRadPerGrid(_segmentCnt));
	}

	public static int GetSnappedLatitudeGridIdx(float _latitudeRad, bool _ceil, int _segmentCnt = 200)
	{
		float latitudeGridIdx = GetLatitudeGridIdx(_latitudeRad, _segmentCnt);
		int num = _round2int(latitudeGridIdx);
		float num2 = latitudeGridIdx - (float)num;
		if (-0.01f < num2 && num2 < 0.01f)
		{
			return num;
		}
		if (!_ceil)
		{
			return Mathf.FloorToInt(latitudeGridIdx);
		}
		return Mathf.CeilToInt(latitudeGridIdx);
	}

	public static int GetSnappedLatitudeGridIdx(Vector3 _npos, bool _ceil, int _segmentCnt = 200)
	{
		float latitudeGridIdx = GetLatitudeGridIdx(_npos, _segmentCnt);
		int num = _round2int(latitudeGridIdx);
		float num2 = latitudeGridIdx - (float)num;
		if (-0.01f < num2 && num2 < 0.01f)
		{
			return num;
		}
		if (!_ceil)
		{
			return Mathf.FloorToInt(latitudeGridIdx);
		}
		return Mathf.CeilToInt(latitudeGridIdx);
	}

	public static int GetLongitudeSegmentCount(float _latitudeRad, int _segmentCnt = 200)
	{
		int num = GetSnappedLatitudeGridIdx(_latitudeRad);
		if (num < 0)
		{
			num = -num;
		}
		if (num > 0)
		{
			num--;
		}
		return PlanetGrid.DetermineLongitudeSegmentCount(num / 5, _segmentCnt);
	}

	public static int GetLongitudeSegmentCount(int _latitudeGridIdx, int _segmentCnt = 200)
	{
		if (_latitudeGridIdx < 0)
		{
			_latitudeGridIdx = -_latitudeGridIdx;
		}
		if (_latitudeGridIdx > 0)
		{
			_latitudeGridIdx--;
		}
		return PlanetGrid.DetermineLongitudeSegmentCount(_latitudeGridIdx / 5, _segmentCnt);
	}

	public static int GetLongitudeSegmentCount(Vector3 _npos, int _segmentCnt = 200)
	{
		int num = GetSnappedLatitudeGridIdx(GetLatitudeRad(_npos));
		if (num < 0)
		{
			num = -num;
		}
		if (num > 0)
		{
			num--;
		}
		return PlanetGrid.DetermineLongitudeSegmentCount(num / 5, _segmentCnt);
	}

	public static int GetMaxLongitudeSegmentCount(Vector3 _nposA, Vector3 _nposB, int _segmentCnt = 200)
	{
		if (_nposA.y * _nposB.y < 0f)
		{
			return PlanetGrid.DetermineLongitudeSegmentCount(0, _segmentCnt);
		}
		int longitudeSegmentCount = GetLongitudeSegmentCount(_nposA, _segmentCnt);
		int longitudeSegmentCount2 = GetLongitudeSegmentCount(_nposB, _segmentCnt);
		if (longitudeSegmentCount <= longitudeSegmentCount2)
		{
			return longitudeSegmentCount2;
		}
		return longitudeSegmentCount;
	}

	public static float GetLongitudeRadPerGrid(Vector3 _npos, int _segmentCnt = 200)
	{
		return MathF.PI * 2f / (float)(GetLongitudeSegmentCount(_npos, _segmentCnt) * 5);
	}

	public static float GetLongitudeRadPerGrid(float _latitudeRad, int _segmentCnt = 200)
	{
		return MathF.PI * 2f / (float)(GetLongitudeSegmentCount(_latitudeRad, _segmentCnt) * 5);
	}

	public static float GetLongitudeRadPerGrid(int _longitudeSegCnt, int _segmentCnt = 200)
	{
		return MathF.PI * 2f / (float)(_longitudeSegCnt * 5);
	}

	public static float GetSnappedLongitudeRad(Vector3 _npos, int _segmentCnt = 200)
	{
		return (float)GetSnappedLongitudeGridIdx(_npos, _segmentCnt) * GetLongitudeRadPerGrid(_npos, _segmentCnt);
	}

	public static float GetSnappedLongitudeRad(Vector3 _npos, bool _ceil, int _segmentCnt = 200)
	{
		return (float)GetSnappedLongitudeGridIdx(_npos, _ceil, _segmentCnt) * GetLongitudeRadPerGrid(_npos, _segmentCnt);
	}

	public static float GetLongitudeGridIdx(Vector3 _npos, int _segmentCnt = 200)
	{
		return GetLongitudeRad(_npos) / GetLongitudeRadPerGrid(_npos, _segmentCnt);
	}

	public static int GetSnappedLongitudeGridIdx(Vector3 _npos, int _segmentCnt = 200)
	{
		return _round2int(GetLongitudeRad(_npos) / GetLongitudeRadPerGrid(_npos, _segmentCnt));
	}

	public static int GetSnappedLongitudeGridIdx(Vector3 _npos, out int _longitudeSegCnt, int _segmentCnt = 200)
	{
		float longitudeRad = GetLongitudeRad(_npos);
		_longitudeSegCnt = GetLongitudeSegmentCount(_npos, _segmentCnt);
		float num = MathF.PI * 2f / (float)(_longitudeSegCnt * 5);
		return _round2int(longitudeRad / num);
	}

	public static int GetSnappedLongitudeGridIdx(Vector3 _npos, bool _ceil, int _segmentCnt = 200)
	{
		float longitudeGridIdx = GetLongitudeGridIdx(_npos, _segmentCnt);
		int num = _round2int(longitudeGridIdx);
		float num2 = longitudeGridIdx - (float)num;
		if (-0.01f < num2 && num2 < 0.01f)
		{
			return num;
		}
		if (!_ceil)
		{
			return Mathf.FloorToInt(longitudeGridIdx);
		}
		return Mathf.CeilToInt(longitudeGridIdx);
	}

	public static Vector3 GetSnappedPoint(Vector3 _npos, int _segmentCnt = 200)
	{
		float num = Mathf.Asin(_npos.y);
		float num2 = Mathf.Atan2(_npos.x, 0f - _npos.z);
		float num3 = num / (MathF.PI * 2f) * (float)_segmentCnt;
		float num4 = PlanetGrid.DetermineLongitudeSegmentCount((int)Mathf.Max(0f, Mathf.Abs(num3) - 0.1f), _segmentCnt);
		float num5 = num2 / (MathF.PI * 2f) * num4;
		num3 = _round(num3 * 5f) / 5f;
		float num6 = _round(num5 * 5f) / 5f;
		num = num3 / (float)_segmentCnt * (MathF.PI * 2f);
		float f = num6 / num4 * (MathF.PI * 2f);
		float y = Mathf.Sin(num);
		float num7 = Mathf.Cos(num);
		float num8 = Mathf.Sin(f);
		float num9 = Mathf.Cos(f);
		return new Vector3(num7 * num8, y, num7 * (0f - num9));
	}

	public static Vector3 GetDir(float _longitudeRad, float _latitudeRad)
	{
		float y = Mathf.Sin(_latitudeRad);
		float num = Mathf.Cos(_latitudeRad);
		float num2 = Mathf.Sin(_longitudeRad);
		float num3 = Mathf.Cos(_longitudeRad);
		return new Vector3(num * num2, y, num * (0f - num3));
	}

	public static BPGratBox GetExtendedGratBox(BPGratBox gratbox, float extend_grid = 0.5f)
	{
		float num = 0f;
		num = ((gratbox.y * gratbox.w > 0f && gratbox.y > 0f) ? GetLongitudeRadPerGrid(gratbox.y) : ((!(gratbox.y * gratbox.w > 0f) || !(gratbox.y < 0f)) ? GetLongitudeRadPerGrid(0f) : GetLongitudeRadPerGrid(gratbox.w)));
		gratbox.Extend(num * extend_grid, GetLatitudeRadPerGrid() * extend_grid);
		return gratbox;
	}

	public static BPGratBox GetExtendedGratBox(BPGratBox gratbox, float extend_lng_grid = 0.5f, float extend_lat_grid = 0.5f)
	{
		float num = 0f;
		num = ((gratbox.y * gratbox.w > 0f && gratbox.y > 0f) ? GetLongitudeRadPerGrid(gratbox.y) : ((!(gratbox.y * gratbox.w > 0f) || !(gratbox.y < 0f)) ? GetLongitudeRadPerGrid(0f) : GetLongitudeRadPerGrid(gratbox.w)));
		gratbox.Extend(num * extend_lng_grid, GetLatitudeRadPerGrid() * extend_lat_grid);
		return gratbox;
	}

	public static Vector3 GetNormalizedDir(Vector3 pos, int _segmentCnt = 200)
	{
		float snappedLongitudeRad = GetSnappedLongitudeRad(pos, _segmentCnt);
		float latitudeRad = GetSnappedLatitudeRad(pos, _segmentCnt);
		float latitudeRad2 = GetLatitudeRad(pos);
		float num = GetLatitudeRadPerGrid() * 0.5f;
		if (latitudeRad2 > MathF.PI / 2f - num || latitudeRad2 < -MathF.PI / 2f + num)
		{
			if (latitudeRad2 > MathF.PI / 2f - num)
			{
				latitudeRad = 1.5702964f;
			}
			if (latitudeRad2 < -MathF.PI / 2f + num)
			{
				latitudeRad = -1.5702964f;
			}
		}
		return GetDir(snappedLongitudeRad, latitudeRad);
	}

	public static Vector3 GetNormalizedPos(Vector3 _npos, int _segmentCnt = 200)
	{
		float snappedLongitudeRad = GetSnappedLongitudeRad(_npos, _segmentCnt);
		float latitudeRad = GetSnappedLatitudeRad(_npos, _segmentCnt);
		float latitudeRad2 = GetLatitudeRad(_npos);
		float num = GetLatitudeRadPerGrid() * 0.5f;
		if (latitudeRad2 > MathF.PI / 2f - num || latitudeRad2 < -MathF.PI / 2f + num)
		{
			if (latitudeRad2 > MathF.PI / 2f - num)
			{
				latitudeRad = 1.5702964f;
			}
			if (latitudeRad2 < -MathF.PI / 2f + num)
			{
				latitudeRad = -1.5702964f;
			}
		}
		return GetDir(snappedLongitudeRad, latitudeRad);
	}

	public static bool IsPolePoint(Vector3 _npos, float _epsilon = 5E-07f)
	{
		return _npos.x * _npos.x + _npos.z * _npos.z < _epsilon;
	}

	public static int GetSnapLongitudeGridWidth(Vector3 _start, Vector3 _end, bool _longitudeDir, int _longitudeSegCnt, int _segmentCnt = 200)
	{
		float longitudeRadPerGrid = GetLongitudeRadPerGrid(_longitudeSegCnt, _segmentCnt);
		return Mathf.RoundToInt(GetLongitudeRadWidth(_start, _end, _longitudeDir) / longitudeRadPerGrid) + 1;
	}

	public static float GetLongitudeRadWidth(Vector3 _start, Vector3 _end, bool _longitudeDir)
	{
		float longitudeRad = GetLongitudeRad(_start);
		float longitudeRad2 = GetLongitudeRad(_end);
		float num = 0f;
		if (_longitudeDir)
		{
			if (longitudeRad2 < longitudeRad)
			{
				return MathF.PI * 2f + longitudeRad2 - longitudeRad;
			}
			return longitudeRad2 - longitudeRad;
		}
		if (longitudeRad < longitudeRad2)
		{
			return MathF.PI * 2f + longitudeRad - longitudeRad2;
		}
		return longitudeRad - longitudeRad2;
	}

	public static float GetLongitudeRadExpand(Vector3 _start, Vector3 _end, float _divideLongitude)
	{
		float longitudeRad = GetLongitudeRad(_start);
		float longitudeRad2 = GetLongitudeRad(_end);
		longitudeRad -= _divideLongitude;
		longitudeRad2 -= _divideLongitude;
		if (longitudeRad <= -1.8E-05f)
		{
			longitudeRad += MathF.PI * 2f;
		}
		if (longitudeRad2 <= -1.8E-05f)
		{
			longitudeRad2 += MathF.PI * 2f;
		}
		return longitudeRad2 - longitudeRad;
	}

	public static float GetLongitudeRadWidth(float _startLongitudeRad, float _endLongitudeRad, float _divideLine)
	{
		if (_startLongitudeRad > _endLongitudeRad)
		{
			_endLongitudeRad += MathF.PI * 2f;
		}
		float num = _startLongitudeRad - _divideLine;
		float num2 = _endLongitudeRad - _divideLine;
		float num3 = 0f;
		num3 = ((Math.Sign(num) == Math.Sign(num2)) ? (num2 - num) : (MathF.PI * 2f - Mathf.Abs(num) - Mathf.Abs(num2)));
		if (!(num3 > 6.2826853f) && !(num3 < 0.0005f))
		{
			return num3;
		}
		return 0f;
	}

	public static float GetLatitudeRadHeight(Vector3 _start, Vector3 _end, bool _latitudeDir)
	{
		float latitudeRad = GetLatitudeRad(_start);
		float latitudeRad2 = GetLatitudeRad(_end);
		if (!_latitudeDir)
		{
			return latitudeRad - latitudeRad2;
		}
		return latitudeRad2 - latitudeRad;
	}

	public static int GetLatitudeGridHeight(Vector3 _start, Vector3 _end, bool _latitudeDir, int _segmentCnt = 200)
	{
		int snappedLatitudeGridIdx = GetSnappedLatitudeGridIdx(_start, _latitudeDir, _segmentCnt);
		return Math.Abs(GetSnappedLatitudeGridIdx(_end, !_latitudeDir, _segmentCnt) - snappedLatitudeGridIdx) + 1;
	}

	public static int GetSnapLatitudeGridHeight(Vector3 _start, Vector3 _end, int _segmentCnt = 200)
	{
		int snappedLatitudeGridIdx = GetSnappedLatitudeGridIdx(_start, _segmentCnt);
		return Math.Abs(GetSnappedLatitudeGridIdx(_end, _segmentCnt) - snappedLatitudeGridIdx) + 1;
	}

	public static BPGratBox GetBoundingRange(PlanetData _planet, PlanetAuxData _auxData, int[] _objIds, int _objCount, float _divideLongitude, uint[] _reformIds)
	{
		int segment = 200;
		if (_planet.aux != null && _planet.aux.activeGrid != null)
		{
			segment = _planet.aux.activeGrid.segment;
		}
		float num = float.MaxValue;
		float num2 = float.MaxValue;
		float num3 = float.MinValue;
		float num4 = float.MinValue;
		bool flag = true;
		EntityData[] entityPool = _planet.factory.entityPool;
		PrebuildData[] prebuildPool = _planet.factory.prebuildPool;
		_ = _planet.factory.factorySystem;
		int num5 = PlanetGrid.DetermineLongitudeSegmentCount(0, segment) * 5;
		for (int i = 0; i < _objCount; i++)
		{
			int num6 = _objIds[i];
			Vector3 pos = ((num6 > 0) ? entityPool[num6].pos.normalized : prebuildPool[-num6].pos.normalized);
			Vector3 normalized = _auxData.Snap(pos, onTerrain: true).normalized;
			bool num7 = normalized.x * normalized.x + normalized.z * normalized.z < 5E-07f;
			float num8 = Mathf.Asin(Mathf.Clamp(pos.y, -0.99999f, 0.99999f));
			float num9 = MathF.PI * 2f / (float)num5;
			float num10 = Mathf.Asin(normalized.y);
			float num11 = Mathf.Atan2(normalized.x, 0f - normalized.z);
			float num13;
			float num12 = (num13 = num10);
			if (num8 > num10 + 0.2f * num9)
			{
				num12 = num10 + num9;
			}
			else if (num8 < num10 - 0.2f * num9)
			{
				num13 = num10 - num9;
			}
			num2 = ((num2 < num12) ? num2 : num12);
			num4 = ((num4 > num13) ? num4 : num13);
			if (!num7)
			{
				flag = false;
				float num14 = num11 - _divideLongitude;
				if (num14 <= -1.8E-05f)
				{
					num14 += MathF.PI * 2f;
				}
				if (num14 < 0f)
				{
					num14 = 0f;
				}
				num = ((num < num14) ? num : num14);
				num3 = ((num3 > num14) ? num3 : num14);
			}
		}
		if (_reformIds != null)
		{
			int num15 = num5 / 2;
			int num16 = num15 / 2;
			float num17 = _divideLongitude / (MathF.PI * 2f);
			num17 = ((num17 < 0f) ? (0.5f - num17) : num17);
			float num18 = MathF.PI * 2f / (float)num5;
			for (int j = 0; j < num15; j++)
			{
				int num19 = PlanetGrid.DetermineLongitudeSegmentCount(((j >= num16) ? (num16 - j) : j) / 5, segment) * 5;
				int num20 = num19 / 2;
				float num21 = MathF.PI * 2f / (float)num19;
				int num22 = (int)(num17 * (float)num19);
				if (num22 >= num19)
				{
					num22 = num19 - 1;
				}
				int num23 = j * num5 + num22;
				if ((_reformIds[num23 >> 5] & (1 << num23)) > 0)
				{
					float num24 = (float)((j >= num16) ? (num16 - j) : (j + 1)) * num18;
					num4 = ((num4 > num24 - num18) ? num4 : (num24 - num18));
					num2 = ((num2 < num24) ? num2 : num24);
					num = 0f;
					num3 = MathF.PI * 2f;
				}
				bool flag2 = false;
				if (num22 >= num20)
				{
					for (int num25 = num22 - 1; num25 >= num20; num25--)
					{
						num23 = j * num5 + num25;
						if (_reformIds[num23 >> 5] == 0)
						{
							num25 = (num23 & -32) - j * num5;
						}
						else if ((_reformIds[num23 >> 5] & (1 << num23)) > 0)
						{
							flag2 = true;
							float num26 = (float)((j >= num16) ? (num16 - j) : (j + 1)) * num18;
							num4 = ((num4 > num26 - num18) ? num4 : (num26 - num18));
							num2 = ((num2 < num26) ? num2 : num26);
							float num27 = (float)(num20 - num25 - 1) * num21 - _divideLongitude;
							if (num27 <= -1.8E-05f)
							{
								num27 += MathF.PI * 2f;
							}
							if (num > num27)
							{
								num = num27;
							}
							break;
						}
					}
					if (!flag2)
					{
						for (int k = 0; k < num20; k++)
						{
							num23 = j * num5 + k;
							if (_reformIds[num23 >> 5] == 0)
							{
								k = (num23 | 0x1F) - j * num5;
							}
							else if ((_reformIds[num23 >> 5] & (1 << num23)) > 0)
							{
								flag2 = true;
								float num28 = (float)((j >= num16) ? (num16 - j) : (j + 1)) * num18;
								num4 = ((num4 > num28 - num18) ? num4 : (num28 - num18));
								num2 = ((num2 < num28) ? num2 : num28);
								float num29 = (float)k * num21 - _divideLongitude;
								if (num29 <= -1.8E-05f)
								{
									num29 += MathF.PI * 2f;
								}
								if (num > num29)
								{
									num = num29;
								}
								break;
							}
						}
					}
					if (!flag2)
					{
						for (int num30 = num19 - 1; num30 > num22; num30--)
						{
							num23 = j * num5 + num30;
							if (_reformIds[num23 >> 5] == 0)
							{
								num30 = (num23 & -32) - j * num5;
							}
							else if ((_reformIds[num23 >> 5] & (1 << num23)) > 0)
							{
								flag2 = true;
								float num31 = (float)((j >= num16) ? (num16 - j) : (j + 1)) * num18;
								num4 = ((num4 > num31 - num18) ? num4 : (num31 - num18));
								num2 = ((num2 < num31) ? num2 : num31);
								float num32 = (float)(num20 - num30 - 1) * num21 - _divideLongitude;
								if (num32 <= -1.8E-05f)
								{
									num32 += MathF.PI * 2f;
								}
								if (num > num32)
								{
									num = num32;
								}
								break;
							}
						}
					}
					if (!flag2)
					{
						continue;
					}
					flag = false;
					flag2 = false;
					for (int l = num22 + 1; l < num19; l++)
					{
						num23 = j * num5 + l;
						if (_reformIds[num23 >> 5] == 0)
						{
							l = (num23 | 0x1F) - j * num5;
						}
						else if ((_reformIds[num23 >> 5] & (1 << num23)) > 0)
						{
							flag2 = true;
							float num33 = (float)(num20 - l) * num21 - _divideLongitude;
							if (num33 <= -1.8E-05f)
							{
								num33 += MathF.PI * 2f;
							}
							if (num3 < num33)
							{
								num3 = num33;
							}
							break;
						}
					}
					if (!flag2)
					{
						for (int num34 = num20 - 1; num34 >= 0; num34--)
						{
							num23 = j * num5 + num34;
							if (_reformIds[num23 >> 5] == 0)
							{
								num34 = (num23 & -32) - j * num5;
							}
							else if ((_reformIds[num23 >> 5] & (1 << num23)) > 0)
							{
								float num35 = (float)(num34 + 1) * num21 - _divideLongitude;
								if (num35 <= -1.8E-05f)
								{
									num35 += MathF.PI * 2f;
								}
								if (num3 < num35)
								{
									num3 = num35;
								}
								break;
							}
						}
					}
					if (flag2)
					{
						continue;
					}
					for (int m = num20; m < num22; m++)
					{
						num23 = j * num5 + m;
						if (_reformIds[num23 >> 5] == 0)
						{
							m = (num23 | 0x1F) - j * num5;
						}
						else if ((_reformIds[num23 >> 5] & (1 << num23)) > 0)
						{
							flag2 = true;
							float num36 = (float)(num20 - m) * num21 - _divideLongitude;
							if (num36 <= -1.8E-05f)
							{
								num36 += MathF.PI * 2f;
							}
							if (num3 < num36)
							{
								num3 = num36;
							}
							break;
						}
					}
					continue;
				}
				for (int n = num22 + 1; n < num20; n++)
				{
					num23 = j * num5 + n;
					if (_reformIds[num23 >> 5] == 0)
					{
						n = (num23 | 0x1F) - j * num5;
					}
					else if ((_reformIds[num23 >> 5] & (1 << num23)) > 0)
					{
						flag2 = true;
						float num37 = (float)((j >= num16) ? (num16 - j) : (j + 1)) * num18;
						num4 = ((num4 > num37 - num18) ? num4 : (num37 - num18));
						num2 = ((num2 < num37) ? num2 : num37);
						float num38 = (float)n * num21 - _divideLongitude;
						if (num38 <= -1.8E-05f)
						{
							num38 += MathF.PI * 2f;
						}
						if (num > num38)
						{
							num = num38;
						}
						break;
					}
				}
				if (!flag2)
				{
					for (int num39 = num19 - 1; num39 >= num20; num39--)
					{
						num23 = j * num5 + num39;
						if (_reformIds[num23 >> 5] == 0)
						{
							num39 = (num23 & -32) - j * num5;
						}
						else if ((_reformIds[num23 >> 5] & (1 << num23)) > 0)
						{
							flag2 = true;
							float num40 = (float)((j >= num16) ? (num16 - j) : (j + 1)) * num18;
							num4 = ((num4 > num40 - num18) ? num4 : (num40 - num18));
							num2 = ((num2 < num40) ? num2 : num40);
							float num41 = (float)(num20 - num39 - 1) * num21 - _divideLongitude;
							if (num41 <= -1.8E-05f)
							{
								num41 += MathF.PI * 2f;
							}
							if (num > num41)
							{
								num = num41;
							}
							break;
						}
					}
				}
				if (!flag2)
				{
					for (int num42 = 0; num42 < num22; num42++)
					{
						num23 = j * num5 + num42;
						if (_reformIds[num23 >> 5] == 0)
						{
							num42 = (num23 | 0x1F) - j * num5;
						}
						else if ((_reformIds[num23 >> 5] & (1 << num23)) > 0)
						{
							flag2 = true;
							float num43 = (float)((j >= num16) ? (num16 - j) : (j + 1)) * num18;
							num4 = ((num4 > num43 - num18) ? num4 : (num43 - num18));
							num2 = ((num2 < num43) ? num2 : num43);
							float num44 = (float)num42 * num21 - _divideLongitude;
							if (num44 <= -1.8E-05f)
							{
								num44 += MathF.PI * 2f;
							}
							if (num > num44)
							{
								num = num44;
							}
							break;
						}
					}
				}
				if (!flag2)
				{
					continue;
				}
				flag = false;
				flag2 = false;
				for (int num45 = num22 - 1; num45 >= 0; num45--)
				{
					num23 = j * num5 + num45;
					if (_reformIds[num23 >> 5] == 0)
					{
						num45 = (num23 & -32) - j * num5;
					}
					else if ((_reformIds[num23 >> 5] & (1 << num23)) > 0)
					{
						flag2 = true;
						float num46 = (float)(num45 + 1) * num21 - _divideLongitude;
						if (num46 <= -1.8E-05f)
						{
							num46 += MathF.PI * 2f;
						}
						if (num3 < num46)
						{
							num3 = num46;
						}
						break;
					}
				}
				if (!flag2)
				{
					for (int num47 = num20; num47 < num19; num47++)
					{
						num23 = j * num5 + num47;
						if (_reformIds[num23 >> 5] == 0)
						{
							num47 = (num23 | 0x1F) - j * num5;
						}
						else if ((_reformIds[num23 >> 5] & (1 << num23)) > 0)
						{
							float num48 = (float)(num20 - num47) * num21 - _divideLongitude;
							if (num48 <= -1.8E-05f)
							{
								num48 += MathF.PI * 2f;
							}
							if (num3 < num48)
							{
								num3 = num48;
							}
							break;
						}
					}
				}
				if (flag2)
				{
					continue;
				}
				for (int num49 = num20 - 1; num49 > num22; num49--)
				{
					num23 = j * num5 + num49;
					if (_reformIds[num23 >> 5] == 0)
					{
						num49 = (num23 & -32) - j * num5;
					}
					else if ((_reformIds[num23 >> 5] & (1 << num23)) > 0)
					{
						flag2 = true;
						float num50 = (float)(num49 + 1) * num21 - _divideLongitude;
						if (num50 <= -1.8E-05f)
						{
							num50 += MathF.PI * 2f;
						}
						if (num3 < num50)
						{
							num3 = num50;
						}
						break;
					}
				}
			}
			if (num2 > num4)
			{
				if (num2 < 0f)
				{
					num2 = num4;
				}
				else
				{
					num4 = num2;
				}
			}
		}
		if (num < 0f)
		{
			num = 0f;
		}
		else if (num > 6.2831674f)
		{
			num = 6.2831674f;
		}
		if (num3 < 0f)
		{
			num3 = 0f;
		}
		else if (num3 > 6.2831674f)
		{
			num3 = 6.2831674f;
		}
		if (flag)
		{
			num = 0f;
			num3 = 6.2831674f;
		}
		num += _divideLongitude;
		num3 += _divideLongitude;
		if (num < -MathF.PI)
		{
			num += MathF.PI * 2f;
		}
		else if (num > MathF.PI)
		{
			num -= MathF.PI * 2f;
		}
		if (num3 < -MathF.PI)
		{
			num3 += MathF.PI * 2f;
		}
		else if (num3 > MathF.PI)
		{
			num3 -= MathF.PI * 2f;
		}
		return new BPGratBox(num, num2, num3, num4);
	}

	public static int GetAreaCount(float _startLatitudeRad, float _endLatitudeRad, int _segmentCnt = 200)
	{
		float latitudeRad = ((_startLatitudeRad > _endLatitudeRad) ? _startLatitudeRad : _endLatitudeRad);
		float latitudeRad2 = ((_startLatitudeRad < _endLatitudeRad) ? _startLatitudeRad : _endLatitudeRad);
		int snappedLatitudeGridIdx = GetSnappedLatitudeGridIdx(latitudeRad, _segmentCnt);
		int snappedLatitudeGridIdx2 = GetSnappedLatitudeGridIdx(latitudeRad2, _segmentCnt);
		int num = 1;
		int num2 = GetLongitudeSegmentCount(snappedLatitudeGridIdx2, _segmentCnt);
		for (int i = snappedLatitudeGridIdx2; i < snappedLatitudeGridIdx; i++)
		{
			int latitudeGridIdx = i + 1;
			int num3 = num2;
			int longitudeSegmentCount = GetLongitudeSegmentCount(latitudeGridIdx, _segmentCnt);
			num2 = longitudeSegmentCount;
			if (num3 != longitudeSegmentCount)
			{
				num++;
			}
		}
		return num;
	}

	public static int SplitGratBoxInTropicAreas(BPGratBox _gratbox, BPGratBox[] _areaBoxes, BPGratBox[] _areaBoxesEx, int _segmentCnt = 200)
	{
		float x = _gratbox.x;
		float y = _gratbox.y;
		float num = _gratbox.z;
		float w = _gratbox.w;
		if (num < x - 1E-05f)
		{
			num += MathF.PI * 2f;
		}
		int snappedLatitudeGridIdx = GetSnappedLatitudeGridIdx(w, _segmentCnt);
		int snappedLatitudeGridIdx2 = GetSnappedLatitudeGridIdx(y, _segmentCnt);
		float latitudeRadPerGrid = GetLatitudeRadPerGrid(_segmentCnt);
		int num2 = 0;
		int num3 = -1;
		float y2 = _gratbox.y;
		_areaBoxes[num2] = BPGratBox.zero;
		_areaBoxes[num2].y = (_areaBoxes[num2].w = y2);
		int num4 = GetLongitudeSegmentCount(snappedLatitudeGridIdx2, _segmentCnt);
		for (int i = snappedLatitudeGridIdx2; i <= snappedLatitudeGridIdx; i++)
		{
			int num5 = ((i + 1 > snappedLatitudeGridIdx) ? snappedLatitudeGridIdx : (i + 1));
			y2 = (float)num5 * latitudeRadPerGrid;
			int num6 = num4;
			int longitudeSegmentCount = GetLongitudeSegmentCount(num5, _segmentCnt);
			num4 = longitudeSegmentCount;
			bool num7 = num6 != longitudeSegmentCount;
			if (num3 < num2)
			{
				float longitudeRadPerGrid = GetLongitudeRadPerGrid(num6, _segmentCnt);
				float d = x / longitudeRadPerGrid;
				float d2 = num / longitudeRadPerGrid;
				float num8 = _round(d);
				d2 = _round(d2);
				float num9 = num8 * longitudeRadPerGrid;
				float num10 = d2 * longitudeRadPerGrid;
				if (num10 > num9 + MathF.PI * 2f - 1E-05f - 4E-06f)
				{
					num10 = num9 + MathF.PI * 2f - longitudeRadPerGrid;
				}
				if (num9 < -MathF.PI)
				{
					num9 += MathF.PI * 2f;
				}
				if (num9 > MathF.PI)
				{
					num9 -= MathF.PI * 2f;
				}
				if (num10 < -MathF.PI)
				{
					num10 += MathF.PI * 2f;
				}
				if (num10 > MathF.PI)
				{
					num10 -= MathF.PI * 2f;
				}
				_areaBoxes[num2].x = num9;
				_areaBoxes[num2].z = num10;
				num3 = num2;
			}
			if (num7)
			{
				num2++;
				_areaBoxes[num2] = BPGratBox.zero;
				_areaBoxes[num2].y = (_areaBoxes[num2].w = y2);
			}
			else
			{
				_areaBoxes[num2].w = y2;
			}
		}
		int num11 = num2 + 1;
		for (int j = 0; j < num11; j++)
		{
			_areaBoxesEx[j] = GetExtendedGratBox(_areaBoxes[j], 0.5f);
		}
		return num11;
	}

	public static Pose GetObjectPose(PlanetFactory factory, int objId)
	{
		if (objId == 0)
		{
			return Pose.identity;
		}
		if (objId > 0)
		{
			return new Pose(factory.entityPool[objId].pos, factory.entityPool[objId].rot);
		}
		return new Pose(factory.prebuildPool[-objId].pos, factory.prebuildPool[-objId].rot);
	}

	public static void GenerateBlueprintData(BlueprintData _blueprintData, PlanetData _planet, PlanetAuxData _auxData, int[] _objIds, int _objCount, float _divideLongitude, uint[] _reformIds, bool hasReform)
	{
		_blueprintData.ResetContentAsEmpty();
		if (_planet == null)
		{
			return;
		}
		PlanetFactory factory = _planet.factory;
		if (factory == null || !_planet.factoryLoaded || (!hasReform && (_objCount <= 0 || _objIds == null)))
		{
			return;
		}
		EntityData[] entityPool = factory.entityPool;
		PrebuildData[] prebuildPool = factory.prebuildPool;
		FactorySystem factorySystem = _planet.factory.factorySystem;
		int num = 200;
		if (_planet.aux != null && _planet.aux.activeGrid != null)
		{
			num = _planet.aux.activeGrid.segment;
		}
		PlatformSystem platformSystem = _planet?.factory?.platformSystem;
		byte[] array = platformSystem?.reformData;
		uint num2 = 0u;
		BPGratBox boundingRange = GetBoundingRange(_planet, _auxData, _objIds, _objCount, _divideLongitude, _reformIds);
		int areaCount = GetAreaCount(boundingRange.y, boundingRange.w, num);
		BPGratBox[] array2 = new BPGratBox[areaCount];
		BPGratBox[] array3 = new BPGratBox[areaCount];
		SplitGratBoxInTropicAreas(boundingRange, array2, array3, num);
		if (_tmp_building_dict == null)
		{
			_tmp_building_dict = new Dictionary<int, BlueprintBuilding>();
		}
		_tmp_building_dict.Clear();
		_blueprintData.areas = new BlueprintArea[areaCount];
		_blueprintData.buildings = new BlueprintBuilding[_objCount];
		for (int i = 0; i < _objCount; i++)
		{
			_blueprintData.buildings[i] = new BlueprintBuilding();
			_blueprintData.buildings[i].index = i;
			_blueprintData.buildings[i].areaIndex = -1;
			_tmp_building_dict[_objIds[i]] = _blueprintData.buildings[i];
		}
		int num3 = 0;
		int num4 = 0;
		float latitudeRadPerGrid = GetLatitudeRadPerGrid(num);
		int num5 = PlanetGrid.DetermineLongitudeSegmentCount(0, num) * 5;
		int num6 = num5 / 4;
		BuildingParameters buildingParameters = default(BuildingParameters);
		for (int j = 0; j < areaCount; j++)
		{
			BPGratBox bPGratBox = array3[j];
			int longitudeSegmentCount = GetLongitudeSegmentCount(GetDir(array2[j].x, array2[j].y), num);
			float longitudeRadPerGrid = GetLongitudeRadPerGrid(longitudeSegmentCount, num);
			int num7 = longitudeSegmentCount * 5;
			int num8 = num7 / 2;
			if (longitudeSegmentCount > num4)
			{
				num4 = longitudeSegmentCount;
				num3 = j;
			}
			for (int k = 0; k < _objCount; k++)
			{
				if (_blueprintData.buildings[k].areaIndex >= 0)
				{
					continue;
				}
				int num9 = _objIds[k];
				bool flag = num9 < 0;
				Vector3 vector = (flag ? prebuildPool[-num9].pos : entityPool[num9].pos);
				Vector3 normalized = vector.normalized;
				float latitudeRad = GetLatitudeRad(normalized);
				float longitudeRad = GetLongitudeRad(normalized);
				Vector3 zero = Vector3.zero;
				Quaternion identity = Quaternion.identity;
				Quaternion identity2 = Quaternion.identity;
				float num10 = 0f;
				short num11 = 0;
				short num12 = 0;
				int num13 = 0;
				if (flag)
				{
					zero = prebuildPool[-num9].pos2;
					identity = prebuildPool[-num9].rot;
					identity2 = prebuildPool[-num9].rot2;
					num11 = prebuildPool[-num9].protoId;
					num12 = prebuildPool[-num9].modelIndex;
					num13 = prebuildPool[-num9].colliderId;
					num10 = prebuildPool[-num9].tilt;
				}
				else
				{
					zero = entityPool[num9].pos;
					identity = entityPool[num9].rot;
					identity2 = entityPool[num9].rot;
					num11 = entityPool[num9].protoId;
					num12 = entityPool[num9].modelIndex;
					int inserterId = entityPool[num9].inserterId;
					if (inserterId != 0)
					{
						zero = factorySystem.inserterPosePool[inserterId].pos2;
						identity2 = factorySystem.inserterPosePool[inserterId].rot2;
					}
					num10 = entityPool[num9].tilt;
				}
				Vector3 normalized2 = zero.normalized;
				float latitudeRad2 = GetLatitudeRad(normalized2);
				float longitudeRad2 = GetLongitudeRad(normalized2);
				float localOffset_z = (vector.magnitude - _planet.realRadius - 0.2f) / 1.3333333f;
				float localOffset_z2 = (zero.magnitude - _planet.realRadius - 0.2f) / 1.3333333f;
				bool num14 = IsPolePoint(normalized);
				bool flag2 = IsPolePoint(normalized2);
				normalized = ((!num14) ? normalized : ((normalized.y > 0f) ? Vector3.up : Vector3.down));
				normalized2 = ((!flag2) ? normalized2 : ((normalized.y > 0f) ? Vector3.up : Vector3.down));
				_blueprintData.buildings[k].areaIndex = j;
				_blueprintData.buildings[k].inputObj = null;
				_blueprintData.buildings[k].outputObj = null;
				_blueprintData.buildings[k].localOffset_x = (longitudeRad - array2[j].x) / longitudeRadPerGrid;
				_blueprintData.buildings[k].localOffset_y = (latitudeRad - array2[j].y) / latitudeRadPerGrid;
				_blueprintData.buildings[k].localOffset_z = localOffset_z;
				_blueprintData.buildings[k].localOffset_x2 = (longitudeRad2 - array2[j].x) / longitudeRadPerGrid;
				_blueprintData.buildings[k].localOffset_y2 = (latitudeRad2 - array2[j].y) / latitudeRadPerGrid;
				_blueprintData.buildings[k].localOffset_z2 = localOffset_z2;
				if (_blueprintData.buildings[k].localOffset_x < -0.5001f)
				{
					_blueprintData.buildings[k].localOffset_x += longitudeSegmentCount * 5;
				}
				if (_blueprintData.buildings[k].localOffset_x2 < -0.5001f)
				{
					_blueprintData.buildings[k].localOffset_x2 += longitudeSegmentCount * 5;
				}
				if (_blueprintData.buildings[k].localOffset_x > -0.5001f + (float)(longitudeSegmentCount * 5))
				{
					_blueprintData.buildings[k].localOffset_x -= longitudeSegmentCount * 5;
				}
				if (_blueprintData.buildings[k].localOffset_x2 > -0.5001f + (float)(longitudeSegmentCount * 5))
				{
					_blueprintData.buildings[k].localOffset_x2 -= longitudeSegmentCount * 5;
				}
				if (num14)
				{
					_blueprintData.buildings[k].localOffset_x = 0f;
				}
				if (flag2)
				{
					_blueprintData.buildings[k].localOffset_x2 = 0f;
				}
				Quaternion quaternion = Maths.SphericalRotation(normalized, 0f);
				Quaternion quaternion2 = Maths.SphericalRotation(normalized2, 0f);
				quaternion.w = 0f - quaternion.w;
				quaternion2.w = 0f - quaternion2.w;
				_blueprintData.buildings[k].yaw = (quaternion * identity).eulerAngles.y;
				_blueprintData.buildings[k].yaw2 = (quaternion2 * identity2).eulerAngles.y;
				_blueprintData.buildings[k].tilt = num10;
				_blueprintData.buildings[k].itemId = num11;
				_blueprintData.buildings[k].modelIndex = num12;
				ModelProto modelProto = LDB.models.Select(num12);
				if (modelProto.prefabDesc.isInserter)
				{
					_blueprintData.buildings[k].inputToSlot = 1;
					_blueprintData.buildings[k].outputFromSlot = 0;
					_blueprintData.buildings[k].pitch = (quaternion * identity).eulerAngles.x;
					_blueprintData.buildings[k].pitch2 = (quaternion2 * identity2).eulerAngles.x;
					_blueprintData.buildings[k].tilt = (quaternion * identity).eulerAngles.z;
					_blueprintData.buildings[k].tilt2 = (quaternion2 * identity2).eulerAngles.z;
					factory.ReadObjectConn(num9, 1, out var isOutput, out var otherObjId, out var otherSlot);
					if (otherObjId != 0 && _tmp_building_dict.ContainsKey(otherObjId))
					{
						_blueprintData.buildings[k].inputObj = _tmp_building_dict[otherObjId];
						ModelProto modelProto2 = ((otherObjId > 0) ? LDB.models.Select(factory.GetEntityData(otherObjId).modelIndex) : LDB.models.Select(factory.GetPrebuildData(-otherObjId).modelIndex));
						_blueprintData.buildings[k].inputFromSlot = (modelProto2.prefabDesc.isBelt ? (-1) : otherSlot);
						_blueprintData.buildings[k].inputOffset = (flag ? prebuildPool[-num9].pickOffset : factory.factorySystem.inserterPool[entityPool[num9].inserterId].pickOffset);
					}
					factory.ReadObjectConn(num9, 0, out isOutput, out otherObjId, out otherSlot);
					if (otherObjId != 0 && _tmp_building_dict.ContainsKey(otherObjId))
					{
						_blueprintData.buildings[k].outputObj = _tmp_building_dict[otherObjId];
						ModelProto modelProto3 = ((otherObjId > 0) ? LDB.models.Select(factory.GetEntityData(otherObjId).modelIndex) : LDB.models.Select(factory.GetPrebuildData(-otherObjId).modelIndex));
						_blueprintData.buildings[k].outputToSlot = (modelProto3.prefabDesc.isBelt ? (-1) : otherSlot);
						_blueprintData.buildings[k].outputOffset = (flag ? prebuildPool[-num9].insertOffset : factory.factorySystem.inserterPool[entityPool[num9].inserterId].insertOffset);
					}
				}
				else if (modelProto.prefabDesc.isBelt)
				{
					if (flag)
					{
						factory.PostRefreshPrebuildDisplay(-num9);
						int num15 = num13 >> 20;
						num13 &= 0xFFFFF;
						_blueprintData.buildings[k].yaw = (quaternion * _planet.physics.colChunks[num15].colliderPool[num13].q).eulerAngles.y;
						_blueprintData.buildings[k].yaw2 = _blueprintData.buildings[k].yaw;
						_blueprintData.buildings[k].tilt = num10;
					}
					_blueprintData.buildings[k].inputToSlot = 1;
					_blueprintData.buildings[k].outputFromSlot = 0;
					factory.ReadObjectConn(num9, 1, out var isOutput2, out var otherObjId2, out var otherSlot2);
					if (otherObjId2 != 0 && _tmp_building_dict.ContainsKey(otherObjId2) && !((otherObjId2 > 0) ? LDB.models.Select(factory.GetEntityData(otherObjId2).modelIndex) : LDB.models.Select(factory.GetPrebuildData(-otherObjId2).modelIndex)).prefabDesc.isBelt)
					{
						_blueprintData.buildings[k].inputObj = _tmp_building_dict[otherObjId2];
						_blueprintData.buildings[k].inputFromSlot = otherSlot2;
					}
					factory.ReadObjectConn(num9, 0, out isOutput2, out otherObjId2, out otherSlot2);
					if (otherObjId2 != 0 && _tmp_building_dict.ContainsKey(otherObjId2))
					{
						_blueprintData.buildings[k].outputObj = _tmp_building_dict[otherObjId2];
						_blueprintData.buildings[k].outputToSlot = otherSlot2;
					}
				}
				else if (modelProto.prefabDesc.multiLevel)
				{
					_blueprintData.buildings[k].inputToSlot = 14;
					_blueprintData.buildings[k].outputFromSlot = 15;
					_blueprintData.buildings[k].inputFromSlot = 15;
					_blueprintData.buildings[k].outputToSlot = 14;
					factory.ReadObjectConn(num9, 14, out var _, out var otherObjId3, out var otherSlot3);
					if (otherObjId3 != 0 && _tmp_building_dict.ContainsKey(otherObjId3))
					{
						_blueprintData.buildings[k].inputObj = _tmp_building_dict[otherObjId3];
						_blueprintData.buildings[k].inputFromSlot = otherSlot3;
					}
				}
				else if (modelProto.prefabDesc.addonType == EAddonType.Storage)
				{
					_blueprintData.buildings[k].inputToSlot = 0;
					factory.ReadObjectConn(num9, 0, out var _, out var otherObjId4, out var otherSlot4);
					if (otherObjId4 != 0 && _tmp_building_dict.ContainsKey(otherObjId4))
					{
						_blueprintData.buildings[k].inputObj = _tmp_building_dict[otherObjId4];
						_blueprintData.buildings[k].inputFromSlot = otherSlot4;
					}
				}
				int _paramCount = 0;
				_blueprintData.buildings[k].parameters = null;
				buildingParameters.CopyFromFactoryObject(num9, factory);
				buildingParameters.ToParamsArray(ref _blueprintData.buildings[k].parameters, ref _paramCount);
				_blueprintData.buildings[k].recipeId = buildingParameters.recipeId;
				_blueprintData.buildings[k].filterId = buildingParameters.filterId;
				if (_blueprintData.buildings[k].parameters == null)
				{
					_blueprintData.buildings[k].parameters = new int[0];
				}
				_blueprintData.buildings[k].content = buildingParameters.content;
			}
			if (_reformIds == null || array == null)
			{
				continue;
			}
			float num16 = bPGratBox.y / latitudeRadPerGrid;
			float num17 = bPGratBox.w / latitudeRadPerGrid;
			int num18 = _round2int(array2[j].x / longitudeRadPerGrid);
			int num19 = _round2int(num17 - num16 + 1f);
			if (_tmp_reform_data == null || _tmp_reform_data.Length < num7 * num19)
			{
				_tmp_reform_data = new byte[num7 * num19];
			}
			else
			{
				Array.Clear(_tmp_reform_data, 0, num7 * num19);
			}
			for (int l = 0; l < num19; l++)
			{
				float num20 = num16 + (float)l;
				if (PlanetGrid.DetermineLongitudeSegmentCount((int)(num20 / 5f), num) != longitudeSegmentCount)
				{
					continue;
				}
				int num21 = (int)((num20 >= 0f) ? num20 : ((float)num6 - num20));
				for (int m = 0; m < num7; m++)
				{
					int num22 = num21 * num5 + m;
					if (_reformIds[num22 >> 5] == 0)
					{
						m = (num22 | 0x1F) - num21 * num5;
					}
					else if ((_reformIds[num22 >> 5] & (uint)(1 << (num22 & 0x1F))) != 0)
					{
						byte b = array[platformSystem.GetReformIndex(m, num21)];
						if ((b & 0xE0) == 224)
						{
							b = 224;
						}
						else
						{
							num2 |= (uint)(1 << (b & 0x1F));
						}
						int num23 = ((m >= num8) ? (num8 - m - 1) : m);
						int num24 = num23 - num18 + ((num23 < num18) ? num7 : 0);
						_tmp_reform_data[l * num7 + num24] = b;
					}
				}
			}
			GenerateReformRect(ref _tmp_reform_list, ref _tmp_reform_open_list, _tmp_reform_data, num7, num19, (byte)j);
		}
		if (_tmp_reform_list != null)
		{
			ref BPReformData reformData = ref _blueprintData.reformData;
			reformData.rects = new BPReformRect[_tmp_reform_list.Count];
			_tmp_reform_list.CopyTo(reformData.rects);
			_tmp_reform_list.Clear();
			reformData.customReformColorMask = num2 & 0xFFFF0000u;
			for (int n = 0; n < 16; n++)
			{
				if ((num2 & (uint)(1 << n + 16)) != 0)
				{
					Color32 color = platformSystem.reformCustomColors[n];
					reformData.customReformColors[n] = (uint)((color.r << 24) | (color.g << 16) | (color.b << 8) | color.a);
				}
			}
		}
		Vector3 vector2 = GetDir(array2[num3].x, array2[num3].y);
		int parentIndex = num3;
		for (int num25 = num3 - 1; num25 >= 0; num25--)
		{
			Vector3 dir = GetDir(array2[num25].x, array2[num25].y);
			int longitudeSegmentCount2 = GetLongitudeSegmentCount(dir, num);
			float longitudeRadPerGrid2 = GetLongitudeRadPerGrid(longitudeSegmentCount2, num);
			_blueprintData.areas[num25] = new BlueprintArea();
			_blueprintData.areas[num25].index = num25;
			_blueprintData.areas[num25].parentIndex = parentIndex;
			_blueprintData.areas[num25].areaSegments = longitudeSegmentCount2;
			IntVector2 tropicAnchorOffset = GetTropicAnchorOffset(dir, vector2, array2[num25].x, _longitudeDir: true, num);
			_blueprintData.areas[num25].tropicAnchor = tropicAnchorOffset.y;
			_blueprintData.areas[num25].anchorLocalOffsetX = tropicAnchorOffset.x;
			float num26 = array2[num25].y - GetLatitudeRad(vector2);
			_blueprintData.areas[num25].anchorLocalOffsetY = _round2int(num26 / latitudeRadPerGrid);
			float num27 = array2[num25].width / longitudeRadPerGrid2;
			float num28 = array2[num25].height / latitudeRadPerGrid;
			_blueprintData.areas[num25].width = (int)(num27 + 1.5f);
			_blueprintData.areas[num25].height = (int)(num28 + 1.5f);
			parentIndex = num25;
			vector2 = dir;
		}
		vector2 = GetDir(array2[num3].x, array2[num3].y);
		parentIndex = num3;
		for (int num29 = num3 + 1; num29 < areaCount; num29++)
		{
			Vector3 dir2 = GetDir(array2[num29].x, array2[num29].y);
			int longitudeSegmentCount3 = GetLongitudeSegmentCount(dir2, num);
			float longitudeRadPerGrid3 = GetLongitudeRadPerGrid(longitudeSegmentCount3, num);
			_blueprintData.areas[num29] = new BlueprintArea();
			_blueprintData.areas[num29].index = num29;
			_blueprintData.areas[num29].parentIndex = parentIndex;
			_blueprintData.areas[num29].areaSegments = longitudeSegmentCount3;
			IntVector2 tropicAnchorOffset2 = GetTropicAnchorOffset(dir2, vector2, array2[num29].x, _longitudeDir: true, num);
			_blueprintData.areas[num29].tropicAnchor = tropicAnchorOffset2.y;
			_blueprintData.areas[num29].anchorLocalOffsetX = tropicAnchorOffset2.x;
			float num30 = array2[num29].y - GetLatitudeRad(vector2);
			_blueprintData.areas[num29].anchorLocalOffsetY = _round2int(num30 / latitudeRadPerGrid);
			float num31 = array2[num29].width / longitudeRadPerGrid3;
			float num32 = array2[num29].height / latitudeRadPerGrid;
			_blueprintData.areas[num29].width = (int)(num31 + 1.5f);
			_blueprintData.areas[num29].height = (int)(num32 + 1.5f);
			parentIndex = num29;
			vector2 = dir2;
		}
		int longitudeSegmentCount4 = GetLongitudeSegmentCount(GetDir(array2[num3].x, array2[num3].y), num);
		float longitudeRadPerGrid4 = GetLongitudeRadPerGrid(longitudeSegmentCount4, num);
		_blueprintData.areas[num3] = new BlueprintArea();
		_blueprintData.areas[num3].index = num3;
		_blueprintData.areas[num3].parentIndex = -1;
		_blueprintData.areas[num3].areaSegments = longitudeSegmentCount4;
		_blueprintData.areas[num3].tropicAnchor = 0;
		_blueprintData.areas[num3].anchorLocalOffsetX = 0;
		_blueprintData.areas[num3].anchorLocalOffsetY = 0;
		float num33 = array2[num3].width / longitudeRadPerGrid4;
		float num34 = array2[num3].height / latitudeRadPerGrid;
		_blueprintData.areas[num3].width = (int)(num33 + 1.5f);
		_blueprintData.areas[num3].height = (int)(num34 + 1.5f);
		int num35 = 0;
		for (int num36 = 0; num36 < _blueprintData.areas.Length; num36++)
		{
			num35 += _blueprintData.areas[num36].height;
		}
		_blueprintData.dragBoxSize_x = _blueprintData.areas[num3].width;
		_blueprintData.dragBoxSize_y = num35;
		if (areaCount == 1)
		{
			_blueprintData.cursorOffset_x = _round2int((float)_blueprintData.areas[num3].width * 0.5f - 0.01f);
			_blueprintData.cursorOffset_y = _round2int((float)_blueprintData.areas[num3].height * 0.5f - 0.01f);
		}
		else
		{
			float num37 = (boundingRange.w - boundingRange.y) * 0.5f + boundingRange.y;
			_blueprintData.cursorOffset_x = _round2int((float)_blueprintData.areas[num3].width * 0.5f - 0.01f);
			_blueprintData.cursorOffset_y = _round2int((num37 - array2[num3].y) / latitudeRadPerGrid);
		}
		_blueprintData.cursorTargetArea = num3;
		_blueprintData.primaryAreaIdx = num3;
		_tmp_building_dict.Clear();
	}

	public static void GenerateReformRect(ref List<BPReformRect> targetList, ref uint[] openList, byte[] originalReformData, int areaWidth, int areaHeight, byte areaIndex)
	{
		if (areaHeight * areaWidth <= 0)
		{
			return;
		}
		if (openList == null || openList.Length < areaWidth)
		{
			openList = new uint[areaWidth];
		}
		else
		{
			Array.Clear(openList, 0, openList.Length);
		}
		if (targetList == null)
		{
			targetList = new List<BPReformRect>(32);
		}
		for (int i = 0; i < areaHeight; i++)
		{
			int num = i * areaWidth;
			int j = 0;
			while (j < areaWidth)
			{
				byte b = originalReformData[num + j];
				if (b >> 5 == 0)
				{
					if (openList[j] != 0)
					{
						ref uint reference = ref openList[j];
						uint num2 = (reference >> 16) & 0xFF;
						BPReformRect item = new BPReformRect
						{
							x = (short)j,
							y = (short)(i - num2),
							w = (byte)((reference >> 8) & 0xFF),
							h = (byte)num2,
							data = (byte)(reference & 0xFF),
							areaIndex = areaIndex
						};
						targetList.Add(item);
						reference = 0u;
					}
					j++;
					continue;
				}
				int num3 = j++;
				for (int num4 = ((j + 254 < areaWidth) ? (j + 254) : areaWidth); j < num4 && originalReformData[num + j] == b; j++)
				{
					if (openList[j] != 0)
					{
						ref uint reference2 = ref openList[j];
						uint num5 = (reference2 >> 16) & 0xFF;
						BPReformRect item2 = new BPReformRect
						{
							x = (short)j,
							y = (short)(i - num5),
							w = (byte)((reference2 >> 8) & 0xFF),
							h = (byte)num5,
							data = (byte)(reference2 & 0xFF),
							areaIndex = areaIndex
						};
						targetList.Add(item2);
						reference2 = 0u;
					}
				}
				ref uint reference3 = ref openList[num3];
				if (reference3 != 0)
				{
					uint num6 = (uint)((j - num3 << 8) | b);
					if ((reference3 & 0xFFFF) == num6)
					{
						if (((reference3 >> 16) & 0xFF) < 254)
						{
							reference3 += 65536u;
							continue;
						}
						BPReformRect item3 = new BPReformRect
						{
							x = (short)num3,
							y = (short)(i - 254),
							w = (byte)((reference3 >> 8) & 0xFF),
							h = byte.MaxValue,
							data = b,
							areaIndex = areaIndex
						};
						targetList.Add(item3);
						reference3 = 0u;
					}
					else
					{
						uint num7 = (reference3 >> 16) & 0xFF;
						BPReformRect item4 = new BPReformRect
						{
							x = (short)num3,
							y = (short)(i - num7),
							w = (byte)((reference3 >> 8) & 0xFF),
							h = (byte)num7,
							data = (byte)(reference3 & 0xFF),
							areaIndex = areaIndex
						};
						targetList.Add(item4);
						reference3 = 0x10000 | num6;
					}
				}
				else
				{
					reference3 = (uint)(0x10000uL | (ulong)(j - num3 << 8) | b);
				}
			}
		}
		for (int k = 0; k < openList.Length; k++)
		{
			if (openList[k] != 0)
			{
				ref uint reference4 = ref openList[k];
				uint num8 = (reference4 >> 16) & 0xFF;
				BPReformRect item5 = new BPReformRect
				{
					x = (short)k,
					y = (short)(areaHeight - num8),
					w = (byte)((reference4 >> 8) & 0xFF),
					h = (byte)num8,
					data = (byte)(reference4 & 0xFF),
					areaIndex = areaIndex
				};
				openList[k] = 0u;
				targetList.Add(item5);
			}
		}
	}

	public static int InitBuildPreviewByBPData(BlueprintData _blueprintData, ref BuildPreview[] _bpArray, int _dotsCursor)
	{
		int num = _blueprintData.buildings.Length;
		int num2 = ((_blueprintData.areas.Length > 1) ? num : (num * _dotsCursor));
		if (_bpArray == null || _bpArray.Length < num2)
		{
			_ = _bpArray;
			_bpArray = new BuildPreview[num2];
		}
		for (int i = 0; i < num2; i++)
		{
			if (_bpArray[i] == null)
			{
				_bpArray[i] = new BuildPreview();
			}
			BuildPreview buildPreview = _bpArray[i];
			buildPreview.ResetAll();
			buildPreview.previewIndex = -1;
			buildPreview.bpgpuiModelId = i + 1;
			buildPreview.bpgpuiModelInstIndex = -1;
			int num3 = i / num * num;
			int num4 = i % num;
			BlueprintBuilding blueprintBuilding = _blueprintData.buildings[num4];
			buildPreview.item = LDB.items.Select(blueprintBuilding.itemId);
			buildPreview.desc = LDB.models.Select(blueprintBuilding.modelIndex).prefabDesc;
			buildPreview.isConnNode = buildPreview.desc.isBelt;
			if (blueprintBuilding.outputObj != null && _bpArray[blueprintBuilding.outputObj.index + num3] == null)
			{
				_bpArray[blueprintBuilding.outputObj.index + num3] = new BuildPreview();
			}
			if (blueprintBuilding.inputObj != null && _bpArray[blueprintBuilding.inputObj.index + num3] == null)
			{
				_bpArray[blueprintBuilding.inputObj.index + num3] = new BuildPreview();
			}
			buildPreview.output = ((blueprintBuilding.outputObj == null) ? null : _bpArray[blueprintBuilding.outputObj.index + num3]);
			buildPreview.input = ((blueprintBuilding.inputObj == null) ? null : _bpArray[blueprintBuilding.inputObj.index + num3]);
			buildPreview.outputFromSlot = blueprintBuilding.outputFromSlot;
			buildPreview.inputToSlot = blueprintBuilding.inputToSlot;
			buildPreview.outputToSlot = blueprintBuilding.outputToSlot;
			buildPreview.inputFromSlot = blueprintBuilding.inputFromSlot;
			buildPreview.inputOffset = blueprintBuilding.inputOffset;
			buildPreview.outputOffset = blueprintBuilding.outputOffset;
			buildPreview.recipeId = blueprintBuilding.recipeId;
			buildPreview.filterId = blueprintBuilding.filterId;
			if (buildPreview.desc.lodCount > 0 && buildPreview.desc.lodMeshes != null && buildPreview.desc.lodMeshes[0] != null)
			{
				buildPreview.needModel = true;
			}
			else
			{
				buildPreview.needModel = false;
			}
			buildPreview.SetParameters(blueprintBuilding.parameters.Length, blueprintBuilding.parameters);
			buildPreview.content = blueprintBuilding.content;
			buildPreview.coverbp = null;
			buildPreview.condition = EBuildCondition.Ok;
		}
		return num2;
	}

	public static Vector3 RecalculateCursorPos(Vector3 _cursorPos, float _yaw, BlueprintData _blueprintData, int _anchorType, int _segmentCnt = 200)
	{
		int num = Mathf.FloorToInt(_yaw / 89.9f);
		float num2 = ((num == 1 || num == 2) ? (-1f) : 1f);
		float num3 = ((num == 2 || num == 3) ? (-1f) : 1f);
		float magnitude = _cursorPos.magnitude;
		Vector3 normalized = _cursorPos.normalized;
		float longitudeRad = GetLongitudeRad(normalized);
		float latitudeRad = GetLatitudeRad(normalized);
		float latitudeRadPerGrid = GetLatitudeRadPerGrid(_segmentCnt);
		int num4 = 0;
		int num5 = 0;
		if (_blueprintData.areas.Length == 1)
		{
			bool flag = _blueprintData.cursorOffset_x * 2 == _blueprintData.areas[0].width;
			bool flag2 = _blueprintData.cursorOffset_y * 2 == _blueprintData.areas[0].height;
			switch (_anchorType)
			{
			case 1:
				num4 -= ((num != 1 && num != 3) ? (_blueprintData.cursorOffset_x * 2 - (flag ? 1 : 0)) : 0);
				num5 -= ((num == 1 || num == 3) ? (_blueprintData.cursorOffset_x * 2 - (flag ? 1 : 0)) : 0);
				break;
			case 2:
				num4 -= ((num == 1 || num == 3) ? _blueprintData.cursorOffset_y : _blueprintData.cursorOffset_x);
				num5 -= ((num == 1 || num == 3) ? _blueprintData.cursorOffset_x : _blueprintData.cursorOffset_y);
				break;
			case 3:
				num4 -= ((num == 1 || num == 3) ? (_blueprintData.cursorOffset_y * 2 - (flag2 ? 1 : 0)) : (_blueprintData.cursorOffset_x * 2 - (flag ? 1 : 0)));
				num5 -= ((num == 1 || num == 3) ? (_blueprintData.cursorOffset_x * 2 - (flag ? 1 : 0)) : (_blueprintData.cursorOffset_y * 2 - (flag2 ? 1 : 0)));
				break;
			case 4:
				num4 -= ((num == 1 || num == 3) ? (_blueprintData.cursorOffset_y * 2 - (flag2 ? 1 : 0)) : 0);
				num5 -= ((num != 1 && num != 3) ? (_blueprintData.cursorOffset_y * 2 - (flag2 ? 1 : 0)) : 0);
				break;
			}
		}
		else
		{
			bool flag3 = _blueprintData.cursorOffset_x * 2 == _blueprintData.areas[_blueprintData.cursorTargetArea].width;
			bool flag4 = _blueprintData.cursorOffset_y * 2 == _blueprintData.areas[_blueprintData.cursorTargetArea].height;
			switch (_anchorType)
			{
			case 0:
				num5 -= ((num == 1 || num == 3) ? (_blueprintData.cursorOffset_x - (flag3 ? 1 : 0)) : (_blueprintData.cursorOffset_y - (flag4 ? 1 : 0)));
				break;
			case 1:
				num4 -= ((num == 1 || num == 3) ? (_blueprintData.cursorOffset_y - (flag4 ? 1 : 0)) : (_blueprintData.cursorOffset_x - (flag3 ? 1 : 0)));
				num5 -= ((num == 1 || num == 3) ? (_blueprintData.cursorOffset_x - (flag3 ? 1 : 0)) : (_blueprintData.cursorOffset_y - (flag4 ? 1 : 0)));
				break;
			case 2:
				num4 -= ((num == 1 || num == 3) ? (_blueprintData.cursorOffset_y * 2 - (flag4 ? 1 : 0)) : (_blueprintData.cursorOffset_x * 2 - (flag3 ? 1 : 0)));
				num5 -= ((num == 1 || num == 3) ? (_blueprintData.cursorOffset_x - (flag3 ? 1 : 0)) : (_blueprintData.cursorOffset_y - (flag4 ? 1 : 0)));
				break;
			}
		}
		latitudeRad += (float)num5 * latitudeRadPerGrid * num3;
		float longitudeRadPerGrid = GetLongitudeRadPerGrid(latitudeRad, _segmentCnt);
		longitudeRad += (float)num4 * longitudeRadPerGrid * num2;
		return GetDir(longitudeRad, latitudeRad) * magnitude;
	}

	public static Vector3 RecoverOldCursorPos(Vector3 _cursorPos, float _yaw, BlueprintData _blueprintData, int _anchorType, int _segmentCnt = 200)
	{
		int num = Mathf.FloorToInt(_yaw / 89.9f);
		float num2 = ((num == 1 || num == 2) ? (-1f) : 1f);
		float num3 = ((num == 2 || num == 3) ? (-1f) : 1f);
		float magnitude = _cursorPos.magnitude;
		Vector3 normalized = _cursorPos.normalized;
		float longitudeRad = GetLongitudeRad(normalized);
		float latitudeRad = GetLatitudeRad(normalized);
		float latitudeRadPerGrid = GetLatitudeRadPerGrid(_segmentCnt);
		int num4 = 0;
		int num5 = 0;
		if (_blueprintData.areas.Length == 1)
		{
			bool flag = _blueprintData.cursorOffset_x * 2 == _blueprintData.areas[0].width;
			bool flag2 = _blueprintData.cursorOffset_y * 2 == _blueprintData.areas[0].height;
			switch (_anchorType)
			{
			case 1:
				num4 += ((num != 1 && num != 3) ? (_blueprintData.cursorOffset_x * 2 - (flag ? 1 : 0)) : 0);
				num5 += ((num == 1 || num == 3) ? (_blueprintData.cursorOffset_x * 2 - (flag ? 1 : 0)) : 0);
				break;
			case 2:
				num4 += ((num == 1 || num == 3) ? _blueprintData.cursorOffset_y : _blueprintData.cursorOffset_x);
				num5 += ((num == 1 || num == 3) ? _blueprintData.cursorOffset_x : _blueprintData.cursorOffset_y);
				break;
			case 3:
				num4 += ((num == 1 || num == 3) ? (_blueprintData.cursorOffset_y * 2 - (flag2 ? 1 : 0)) : (_blueprintData.cursorOffset_x * 2 - (flag ? 1 : 0)));
				num5 += ((num == 1 || num == 3) ? (_blueprintData.cursorOffset_x * 2 - (flag ? 1 : 0)) : (_blueprintData.cursorOffset_y * 2 - (flag2 ? 1 : 0)));
				break;
			case 4:
				num4 += ((num == 1 || num == 3) ? (_blueprintData.cursorOffset_y * 2 - (flag2 ? 1 : 0)) : 0);
				num5 += ((num != 1 && num != 3) ? (_blueprintData.cursorOffset_y * 2 - (flag2 ? 1 : 0)) : 0);
				break;
			}
		}
		else
		{
			int num6 = 0;
			int num7 = 0;
			for (int i = 0; i < _blueprintData.areas.Length; i++)
			{
				num7 += _blueprintData.areas[i].height;
				if (num7 > Mathf.Abs(_blueprintData.cursorOffset_y))
				{
					num6 = i;
					break;
				}
			}
			int num8 = _round2int((float)_blueprintData.areas[num6].width * 0.5f - 0.01f);
			bool flag3 = num8 * 2 == _blueprintData.areas[num6].width;
			bool flag4 = _blueprintData.cursorOffset_y * 2 == _blueprintData.areas[_blueprintData.cursorTargetArea].height;
			switch (_anchorType)
			{
			case 0:
				num5 += ((num == 1 || num == 3) ? (num8 - (flag3 ? 1 : 0)) : (_blueprintData.cursorOffset_y - (flag4 ? 1 : 0)));
				break;
			case 1:
				num4 += ((num == 1 || num == 3) ? (_blueprintData.cursorOffset_y - (flag4 ? 1 : 0)) : (num8 - (flag3 ? 1 : 0)));
				num5 += ((num == 1 || num == 3) ? (num8 - (flag3 ? 1 : 0)) : (_blueprintData.cursorOffset_y - (flag4 ? 1 : 0)));
				break;
			case 2:
				num4 += ((num == 1 || num == 3) ? (_blueprintData.cursorOffset_y * 2 - (flag4 ? 1 : 0)) : (num8 * 2 - (flag3 ? 1 : 0)));
				num5 += ((num == 1 || num == 3) ? (num8 - (flag3 ? 1 : 0)) : (_blueprintData.cursorOffset_y - (flag4 ? 1 : 0)));
				break;
			}
		}
		latitudeRad += (float)num5 * latitudeRadPerGrid * num3;
		float longitudeRadPerGrid = GetLongitudeRadPerGrid(latitudeRad, _segmentCnt);
		longitudeRad += (float)num4 * longitudeRadPerGrid * num2;
		return GetDir(longitudeRad, latitudeRad) * magnitude;
	}

	public static void RefreshBuildPreview(PlanetData _planet, BlueprintData _blueprintData, BuildPreview[] _bpArray, ref byte[] reformPreviewData, bool useReform, Vector3[] _dots, int _dotsCursor, IntVector4[] _tropicGratBoxConditionInfo, float _yaw, bool autoBuryBase, int _segmentCnt = 200)
	{
		_dotsCursor = ((_blueprintData.areas.Length > 1) ? 1 : _dotsCursor);
		Vector4[] array = new Vector4[(_blueprintData.areas.Length > 1) ? _blueprintData.areas.Length : _dotsCursor];
		int primaryAreaIdx = _blueprintData.primaryAreaIdx;
		BlueprintArea blueprintArea = _blueprintData.areas[primaryAreaIdx];
		float latitudeRadPerGrid = GetLatitudeRadPerGrid(_segmentCnt);
		int num = Mathf.FloorToInt(_yaw / 89.9f);
		float num2 = ((num == 1 || num == 2) ? (-1f) : 1f);
		float num3 = ((num == 2 || num == 3) ? (-1f) : 1f);
		bool flag = num2 < 0f;
		bool flag2 = num3 < 0f;
		for (int i = 0; i < _dotsCursor; i++)
		{
			float _longitude = 0f;
			float _latitude = 0f;
			Vector3 normalized = _dots[i].normalized;
			GetLongitudeLatitudeRad(normalized, ref _longitude, ref _latitude);
			_latitude = Mathf.Clamp(_latitude, -MathF.PI / 2f, MathF.PI / 2f);
			float longitudeRadPerGrid = GetLongitudeRadPerGrid(normalized, _segmentCnt);
			int curWidth = blueprintArea.width;
			int curHeight = blueprintArea.height;
			Vector4 vector = RecalculateRotateStartAndEndRad(_yaw, blueprintArea.width, blueprintArea.height, _longitude, _latitude, longitudeRadPerGrid, latitudeRadPerGrid, ref curWidth, ref curHeight);
			_longitude = vector.x;
			_latitude = vector.y;
			float num4 = vector.z;
			float w = vector.w;
			int num5 = ((_dotsCursor > 1) ? i : primaryAreaIdx);
			if ((float)(curWidth - 1) * longitudeRadPerGrid > MathF.PI * 2f - longitudeRadPerGrid + 1E-05f)
			{
				num4 = _longitude + MathF.PI * 2f - longitudeRadPerGrid;
			}
			array[num5].x = _longitude;
			array[num5].y = _latitude;
			array[num5].z = Mathf.Repeat(num4 + MathF.PI, MathF.PI * 2f) - MathF.PI;
			array[num5].w = w;
		}
		if (_dotsCursor == 1)
		{
			for (int j = 0; j < _blueprintData.areas.Length; j++)
			{
				int num6 = -1;
				if (j != primaryAreaIdx)
				{
					if (j < primaryAreaIdx)
					{
						num6 = primaryAreaIdx - j - 1;
					}
					if (j > primaryAreaIdx)
					{
						num6 = j;
					}
					BlueprintArea blueprintArea2 = _blueprintData.areas[num6];
					float num7 = ((num2 < 0f) ? array[blueprintArea2.parentIndex].z : array[blueprintArea2.parentIndex].x);
					float num8 = ((num3 < 0f) ? array[blueprintArea2.parentIndex].w : array[blueprintArea2.parentIndex].y);
					float longitudeRadPerGrid2 = GetLongitudeRadPerGrid(num8, _segmentCnt);
					float num9 = num8 + (float)blueprintArea2.anchorLocalOffsetY * latitudeRadPerGrid * num3;
					float longitudeRadPerGrid3 = GetLongitudeRadPerGrid(num9, _segmentCnt);
					float startLng = num7 + (float)blueprintArea2.tropicAnchor * longitudeRadPerGrid2 * num2 - (float)blueprintArea2.anchorLocalOffsetX * longitudeRadPerGrid3 * num2;
					num9 = Mathf.Clamp(num9, -MathF.PI / 2f, MathF.PI / 2f);
					int curWidth2 = blueprintArea2.width;
					int curHeight2 = blueprintArea2.height;
					Vector4 vector2 = RecalculateRotateStartAndEndRad(_yaw, blueprintArea2.width, blueprintArea2.height, startLng, num9, longitudeRadPerGrid3, latitudeRadPerGrid, ref curWidth2, ref curHeight2);
					startLng = vector2.x;
					num9 = vector2.y;
					float num10 = vector2.z;
					float w2 = vector2.w;
					if ((float)(curWidth2 - 1) * longitudeRadPerGrid3 > MathF.PI * 2f - longitudeRadPerGrid3 + 1E-05f)
					{
						num10 = startLng + MathF.PI * 2f - longitudeRadPerGrid3;
					}
					array[num6].x = startLng;
					array[num6].y = num9;
					array[num6].z = Mathf.Repeat(num10 + MathF.PI, MathF.PI * 2f) - MathF.PI;
					array[num6].w = w2;
				}
			}
		}
		if (useReform)
		{
			BPReformData reformData = _blueprintData.reformData;
			if (reformData != null && reformData.rects?.Length > 0 && _planet.factory?.platformSystem != null)
			{
				float realRadius = _planet.realRadius;
				PlatformSystem platformSystem = _planet.factory.platformSystem;
				_ = _planet.factory.enemySystem;
				_ = _planet.factory.enemyPool;
				platformSystem.EnsureReformData();
				if (reformPreviewData == null || reformPreviewData.Length < platformSystem.maxReformCount)
				{
					reformPreviewData = new byte[platformSystem.maxReformCount];
				}
				else
				{
					Array.Clear(reformPreviewData, 0, reformPreviewData.Length);
				}
				ref BPReformRect[] rects = ref _blueprintData.reformData.rects;
				float num11 = _segmentCnt * 5 / 2;
				float num12 = num11 / 2f;
				HashSet<int> hashSet = null;
				for (int k = 0; k < _dotsCursor; k++)
				{
					for (int l = 0; l < rects.Length; l++)
					{
						ref BPReformRect reference = ref rects[l];
						int areaIndex = reference.areaIndex;
						float num13;
						float num14;
						int num15;
						int num16;
						switch (num)
						{
						case 1:
							num13 = (float)(-reference.y) + 0.5f;
							num14 = (float)reference.x + 0.5f;
							num15 = reference.h;
							num16 = reference.w;
							break;
						case 2:
							num13 = (float)(-reference.x) - 0.5f;
							num14 = (float)(-reference.y) + 0.5f;
							num15 = reference.w;
							num16 = reference.h;
							break;
						case 3:
							num13 = (float)reference.y - 0.5f;
							num14 = (float)(-reference.x) - 0.5f;
							num15 = reference.h;
							num16 = reference.w;
							break;
						default:
							num13 = (float)reference.x + 0.5f;
							num14 = (float)reference.y - 0.5f;
							num15 = reference.w;
							num16 = reference.h;
							break;
						}
						ref Vector4 reference2 = ref array[k + areaIndex];
						float num17 = (flag2 ? reference2.w : reference2.y) / latitudeRadPerGrid;
						if (_blueprintData.areas.Length != 0)
						{
							num17 += ((num17 > 0f) ? (-0.4f) : 0.4f);
						}
						int num18 = PlanetGrid.DetermineLongitudeSegmentCount((int)(num17 / 5f), _segmentCnt) * 5;
						float num19 = MathF.PI * 2f / (float)num18;
						num17 += num14;
						for (int m = 0; m < num16; m++)
						{
							float num20 = num17 + num3 * (float)m;
							float num21 = PlanetGrid.DetermineLongitudeSegmentCount((int)(num20 / 5f), _segmentCnt) * 5;
							int num22 = (int)((num20 >= 0f) ? num20 : (num12 - num20));
							if ((float)num22 >= num11 || num22 < 0)
							{
								continue;
							}
							if (num21 != (float)num18)
							{
								_tropicGratBoxConditionInfo[k + areaIndex].x = 1;
							}
							float num23 = num21 / 2f;
							float num24 = MathF.PI * 2f / num21;
							float num25 = (flag ? reference2.z : reference2.x) / num24 + num13 * num19 / num24;
							float num26 = num2 * num19 / num24;
							for (int n = 0; n < num15; n++)
							{
								float num27 = num25 + num26 * (float)n;
								num27 = Mathf.Repeat(num27 + num23, num21) - num23;
								if (num27 <= 0f - num23 + 0.1f)
								{
									num27 = ((num27 <= 0f - num23) ? (0f - num23 + 0.5f) : (num23 - 0.5f));
								}
								int x = (int)((num27 >= 0f) ? num27 : (num23 - num27));
								int reformIndex = platformSystem.GetReformIndex(x, num22);
								if (reformPreviewData[reformIndex] != 0)
								{
									continue;
								}
								if (platformSystem.IsReformBanned(reformIndex))
								{
									float f = num20 / num11 * MathF.PI;
									float f2 = num27 / num21 * (MathF.PI * 2f);
									float num28 = Mathf.Cos(f);
									Vector3 vector3 = new Vector3(num28 * Mathf.Sin(f2), Mathf.Sin(f), num28 * (0f - Mathf.Cos(f2))) * realRadius;
									reformPreviewData[reformIndex] = byte.MaxValue;
									List<PlatformSystem.StateArea> stateAreas = platformSystem.stateAreas;
									if (stateAreas == null || stateAreas.Count <= 0)
									{
										continue;
									}
									foreach (PlatformSystem.StateArea item2 in stateAreas)
									{
										if ((item2.state & 1) != 1 || !((item2.pos - vector3).sqrMagnitude <= (item2.radius + 3f) * (item2.radius + 3f)))
										{
											continue;
										}
										FindReformIdxInBannedCircle(item2.pos, item2.radius, _segmentCnt, (int)num11 * 2, realRadius, platformSystem);
										if (tmpIntHashSet.Contains(reformIndex) && autoBuryBase && item2.areaId >> 24 == 2)
										{
											int item = (int)(item2.areaId & 0xFFFFFF);
											if (hashSet == null)
											{
												hashSet = _planet.factory.GetRemovableDFGBaseRuinIds();
											}
											if (hashSet.Contains(item))
											{
												foreach (int item3 in tmpIntHashSet)
												{
													reformPreviewData[item3] = reference.data;
												}
												break;
											}
										}
										foreach (int item4 in tmpIntHashSet)
										{
											reformPreviewData[item4] = byte.MaxValue;
										}
									}
								}
								else
								{
									reformPreviewData[reformIndex] = reference.data;
								}
							}
						}
					}
				}
			}
		}
		int num29 = _blueprintData.buildings.Length;
		_ = _blueprintData.areas.Length;
		_ = 1;
		Vector3 zero = Vector3.zero;
		for (int num30 = 0; num30 < _blueprintData.buildings.Length; num30++)
		{
			BlueprintBuilding blueprintBuilding = _blueprintData.buildings[num30];
			if (blueprintBuilding.index < 0)
			{
				continue;
			}
			for (int num31 = 0; num31 < _dotsCursor; num31++)
			{
				BuildPreview buildPreview = _bpArray[num29 * num31 + num30];
				if (buildPreview.bpgpuiModelId >= 0)
				{
					ref Vector4 reference3 = ref array[num31 + blueprintBuilding.areaIndex];
					float num32 = (flag ? reference3.z : reference3.x);
					float num33 = (flag2 ? reference3.w : reference3.y);
					float longitudeRadPerGrid4 = GetLongitudeRadPerGrid(num33, _segmentCnt);
					Vector2 vector4 = TransitionWidthAndHeight(_yaw, blueprintBuilding.localOffset_x, blueprintBuilding.localOffset_y);
					Vector2 vector5 = TransitionWidthAndHeight(_yaw, blueprintBuilding.localOffset_x2, blueprintBuilding.localOffset_y2);
					float longitudeRad = num32 + vector4.x * longitudeRadPerGrid4 * num2;
					float num34 = num33 + vector4.y * latitudeRadPerGrid * num3;
					float longitudeRad2 = num32 + vector5.x * longitudeRadPerGrid4 * num2;
					float num35 = num33 + vector5.y * latitudeRadPerGrid * num3;
					num34 = ((Math.Abs(num34) > MathF.PI / 2f) ? (MathF.PI / 2f * (float)Math.Sign(num34)) : num34);
					num35 = ((Math.Abs(num35) > MathF.PI / 2f) ? (MathF.PI / 2f * (float)Math.Sign(num35)) : num35);
					Vector3 dir = GetDir(longitudeRad, num34);
					Vector3 dir2 = GetDir(longitudeRad2, num35);
					Quaternion lrot = Maths.SphericalRotation(dir, blueprintBuilding.yaw - (float)num * 90f);
					Quaternion lrot2 = Maths.SphericalRotation(dir2, blueprintBuilding.yaw2 - (float)num * 90f);
					if (buildPreview.desc.isInserter)
					{
						lrot = Maths.SphericalRotation(dir, 0f) * Quaternion.Euler(blueprintBuilding.pitch, blueprintBuilding.yaw - (float)num * 90f, blueprintBuilding.tilt);
						lrot2 = Maths.SphericalRotation(dir2, 0f) * Quaternion.Euler(blueprintBuilding.pitch2, blueprintBuilding.yaw2 - (float)num * 90f, blueprintBuilding.tilt2);
					}
					buildPreview.lpos = dir * (blueprintBuilding.localOffset_z * 1.3333333f + 0.2f + _planet.realRadius);
					buildPreview.lpos2 = dir2 * (blueprintBuilding.localOffset_z2 * 1.3333333f + 0.2f + _planet.realRadius);
					buildPreview.lrot = lrot;
					buildPreview.lrot2 = lrot2;
					buildPreview.tilt = blueprintBuilding.tilt;
					buildPreview.coverObjId = 0;
					buildPreview.objId = 0;
					buildPreview.condition = EBuildCondition.Ok;
					IntVector4 intVector = _tropicGratBoxConditionInfo[num31 + blueprintBuilding.areaIndex];
					if (intVector.y > 0)
					{
						buildPreview.condition = EBuildCondition.BlueprintAreaNotEnoughSpace;
					}
					else if (intVector.x > 0)
					{
						buildPreview.condition = EBuildCondition.BlueprintAreaCrossTropic;
					}
					else if (intVector.z > 0)
					{
						buildPreview.condition = EBuildCondition.BlueprintNotAlignTropicAnchor;
					}
					else if (intVector.w > 0)
					{
						buildPreview.condition = EBuildCondition.BlueprintWrongTropicRatio;
					}
				}
			}
		}
		for (int num36 = 0; num36 < _blueprintData.buildings.Length; num36++)
		{
			BlueprintBuilding blueprintBuilding2 = _blueprintData.buildings[num36];
			if (blueprintBuilding2.index < 0)
			{
				continue;
			}
			for (int num37 = 0; num37 < _dotsCursor; num37++)
			{
				BuildPreview buildPreview2 = _bpArray[num29 * num37 + num36];
				if (buildPreview2.bpgpuiModelId < 0)
				{
					continue;
				}
				if (buildPreview2.desc.isInserter)
				{
					if (buildPreview2.input != null && buildPreview2.input.desc.slotPoses.Length > buildPreview2.inputFromSlot && !buildPreview2.input.desc.isBelt)
					{
						Pose pose = buildPreview2.input.desc.slotPoses[buildPreview2.inputFromSlot];
						Pose transformedBy = pose.GetTransformedBy(new Pose(buildPreview2.input.lpos, buildPreview2.input.lrot));
						zero = transformedBy.position - buildPreview2.lpos;
						buildPreview2.lpos = transformedBy.position;
						buildPreview2.lrot = transformedBy.rotation;
						float num38 = _planet.aux.activeGrid.CalcLocalGridSize(buildPreview2.input.lpos, transformedBy.forward);
						if (buildPreview2.output != null && buildPreview2.output.desc.isBelt)
						{
							if (Mathf.Abs(Vector3.Dot((buildPreview2.lpos2 - buildPreview2.lpos).normalized, buildPreview2.output.lrot.Forward())) < 0.5f)
							{
								Vector3 vector6 = buildPreview2.lrot2.Forward();
								float num39 = Vector3.Dot(zero, vector6);
								buildPreview2.lpos2 += zero - vector6 * num39;
							}
						}
						else if (buildPreview2.output == null)
						{
							buildPreview2.lpos2 = buildPreview2.lpos + transformedBy.forward * num38 * buildPreview2.parameters[0];
							buildPreview2.lrot2 = transformedBy.rotation;
						}
						float num40 = zero.magnitude / num38;
						if (num40 > 0.8f)
						{
							float num41 = Mathf.Abs(Vector3.Dot(transformedBy.right, zero));
							if (buildPreview2.input.desc.isSilo)
							{
								if (num40 > 2.5f && num41 > 2.5f)
								{
									buildPreview2.condition = EBuildCondition.ErrorInserterData;
								}
							}
							else if (num41 > 0.5f)
							{
								buildPreview2.condition = EBuildCondition.ErrorInserterData;
							}
							else if (num41 < 0.1f && num40 > 1.6f)
							{
								buildPreview2.condition = EBuildCondition.ErrorInserterData;
							}
							else if (num41 >= 0.1f && num40 > 0.8f)
							{
								buildPreview2.condition = EBuildCondition.ErrorInserterData;
							}
						}
						if (Vector3.Dot(transformedBy.forward, (buildPreview2.lpos2 - buildPreview2.lpos).normalized) < 0f)
						{
							buildPreview2.condition = EBuildCondition.ErrorInserterData;
						}
					}
					if (buildPreview2.output != null && buildPreview2.output.desc.slotPoses.Length > buildPreview2.outputToSlot && !buildPreview2.output.desc.isBelt)
					{
						Pose pose2 = buildPreview2.output.desc.slotPoses[buildPreview2.outputToSlot];
						Pose transformedBy2 = pose2.GetTransformedBy(new Pose(buildPreview2.output.lpos, buildPreview2.output.lrot));
						zero = transformedBy2.position - buildPreview2.lpos2;
						buildPreview2.lpos2 = transformedBy2.position;
						buildPreview2.lrot2 = transformedBy2.rotation * Quaternion.Euler(0f, 180f, 0f);
						float num42 = _planet.aux.activeGrid.CalcLocalGridSize(buildPreview2.output.lpos, transformedBy2.forward);
						if (buildPreview2.input != null && buildPreview2.input.desc.isBelt)
						{
							if (Mathf.Abs(Vector3.Dot((buildPreview2.lpos2 - buildPreview2.lpos).normalized, buildPreview2.input.lrot.Forward())) < 0.5f)
							{
								Vector3 vector7 = buildPreview2.lrot.Forward();
								float num43 = Vector3.Dot(zero, vector7);
								buildPreview2.lpos += zero - vector7 * num43;
							}
						}
						else if (buildPreview2.input == null)
						{
							buildPreview2.lpos = buildPreview2.lpos2 + transformedBy2.forward * num42 * buildPreview2.parameters[0];
							buildPreview2.lrot = buildPreview2.lrot2;
						}
						float num44 = zero.magnitude / num42;
						if (num44 > 0.8f)
						{
							float num45 = Mathf.Abs(Vector3.Dot(transformedBy2.right, zero));
							if (buildPreview2.output.desc.isSilo)
							{
								if (num44 > 2.4f && num45 > 2.4f)
								{
									buildPreview2.condition = EBuildCondition.ErrorInserterData;
								}
							}
							else if (num45 > 0.5f)
							{
								buildPreview2.condition = EBuildCondition.ErrorInserterData;
							}
							else if (num45 < 0.1f && num44 > 1.6f)
							{
								buildPreview2.condition = EBuildCondition.ErrorInserterData;
							}
							else if (num45 >= 0.1f && num44 > 0.8f)
							{
								buildPreview2.condition = EBuildCondition.ErrorInserterData;
							}
						}
						if (Vector3.Dot(transformedBy2.forward, (buildPreview2.lpos - buildPreview2.lpos2).normalized) < 0f)
						{
							buildPreview2.condition = EBuildCondition.ErrorInserterData;
						}
					}
				}
				if (_blueprintData.areas[blueprintBuilding2.areaIndex].areaSegments != 4)
				{
					continue;
				}
				if (buildPreview2.desc.isBelt)
				{
					if (buildPreview2.output != null && buildPreview2.output.desc.isBelt)
					{
						if (IsPolePoint(buildPreview2.lpos))
						{
							buildPreview2.lrot = buildPreview2.output.lrot;
							buildPreview2.lrot2 = buildPreview2.output.lrot2;
						}
						if (IsPolePoint(buildPreview2.output.lpos))
						{
							buildPreview2.output.lrot = buildPreview2.lrot;
							buildPreview2.output.lrot2 = buildPreview2.lrot2;
						}
					}
					if (buildPreview2.input != null && !buildPreview2.input.desc.isBelt && !buildPreview2.input.desc.isInserter && IsPolePoint(buildPreview2.input.lpos) && (buildPreview2.input.desc.slotPoses.Length > buildPreview2.inputFromSlot || buildPreview2.input.desc.portPoses.Length > buildPreview2.inputFromSlot))
					{
						float num46 = Mathf.Sign(buildPreview2.input.lpos.y);
						Pose transformedBy3 = ((buildPreview2.input.desc.slotPoses.Length > buildPreview2.inputFromSlot) ? buildPreview2.input.desc.slotPoses[buildPreview2.inputFromSlot] : buildPreview2.input.desc.portPoses[buildPreview2.inputFromSlot]).GetTransformedBy(new Pose(buildPreview2.input.lpos, buildPreview2.input.lrot));
						Pose pose3 = new Pose(buildPreview2.lpos, buildPreview2.lrot);
						float value = Vector3.Dot(pose3.forward, transformedBy3.forward);
						float num47 = Mathf.Sign(Vector3.Dot(Vector3.Cross(rhs: Vector3.up * num46, lhs: pose3.forward), transformedBy3.forward));
						float num48 = Mathf.Acos(Mathf.Clamp(value, -1f, 1f)) / MathF.PI * 180f * num47;
						num48 = (float)Mathf.RoundToInt(num48 / 18f) * 18f;
						float num49 = Quaternion.Angle(Quaternion.LookRotation(Vector3.forward * num46, buildPreview2.input.lpos.normalized), buildPreview2.input.lrot);
						buildPreview2.input.lrot = Maths.SphericalRotation(buildPreview2.input.lpos.normalized, num49 + num48);
						buildPreview2.input.lrot2 = buildPreview2.input.lrot;
					}
					if (buildPreview2.output != null && !buildPreview2.output.desc.isBelt && !buildPreview2.output.desc.isInserter && IsPolePoint(buildPreview2.output.lpos) && (buildPreview2.output.desc.slotPoses.Length > buildPreview2.outputToSlot || buildPreview2.output.desc.portPoses.Length > buildPreview2.outputToSlot))
					{
						float num50 = Mathf.Sign(buildPreview2.output.lpos.y);
						Pose transformedBy4 = ((buildPreview2.output.desc.slotPoses.Length > buildPreview2.outputToSlot) ? buildPreview2.output.desc.slotPoses[buildPreview2.outputToSlot] : buildPreview2.output.desc.portPoses[buildPreview2.outputToSlot]).GetTransformedBy(new Pose(buildPreview2.output.lpos, buildPreview2.output.lrot));
						Pose pose4 = new Pose(buildPreview2.lpos, buildPreview2.lrot);
						float value2 = Vector3.Dot(-pose4.forward, transformedBy4.forward);
						float num51 = Mathf.Sign(Vector3.Dot(Vector3.Cross(rhs: Vector3.up * num50, lhs: -pose4.forward), transformedBy4.forward));
						float num52 = Mathf.Acos(Mathf.Clamp(value2, -1f, 1f)) / MathF.PI * 180f * num51;
						num52 = (float)Mathf.RoundToInt(num52 / 18f) * 18f;
						float num53 = Quaternion.Angle(Quaternion.LookRotation(Vector3.forward * num50, buildPreview2.output.lpos.normalized), buildPreview2.output.lrot);
						buildPreview2.output.lrot = Maths.SphericalRotation(buildPreview2.output.lpos.normalized, num53 + num52);
						buildPreview2.output.lrot2 = buildPreview2.output.lrot;
					}
				}
				if (!buildPreview2.desc.isInserter)
				{
					continue;
				}
				if (buildPreview2.input != null && IsPolePoint(buildPreview2.input.lpos) && buildPreview2.input.desc.slotPoses.Length > buildPreview2.inputFromSlot)
				{
					if (buildPreview2.input.desc.isBelt)
					{
						if (buildPreview2.input.output != null && buildPreview2.input.output.desc.isBelt)
						{
							if (IsPolePoint(buildPreview2.input.lpos))
							{
								buildPreview2.input.lrot = buildPreview2.input.output.lrot;
								buildPreview2.input.lrot2 = buildPreview2.input.output.lrot2;
							}
							if (IsPolePoint(buildPreview2.input.output.lpos))
							{
								buildPreview2.input.output.lrot = buildPreview2.input.lrot;
								buildPreview2.input.output.lrot2 = buildPreview2.input.lrot2;
							}
						}
						buildPreview2.lrot = buildPreview2.input.lrot * Quaternion.Euler(0f, 90f, 0f);
					}
					else
					{
						float num54 = Mathf.Sign(buildPreview2.input.lpos.y);
						Pose pose5 = buildPreview2.input.desc.slotPoses[buildPreview2.inputFromSlot];
						Pose transformedBy5 = pose5.GetTransformedBy(new Pose(buildPreview2.input.lpos, buildPreview2.input.lrot));
						Pose pose6 = new Pose(buildPreview2.lpos, buildPreview2.lrot);
						float value3 = Vector3.Dot(pose6.forward, transformedBy5.forward);
						float num55 = Mathf.Sign(Vector3.Dot(Vector3.Cross(rhs: Vector3.up * num54, lhs: pose6.forward), transformedBy5.forward));
						float num56 = Mathf.Acos(Mathf.Clamp(value3, -1f, 1f)) / MathF.PI * 180f * num55;
						num56 = (float)Mathf.RoundToInt(num56 / 18f) * 18f;
						float num57 = Quaternion.Angle(Quaternion.LookRotation(Vector3.forward * num54, buildPreview2.input.lpos.normalized), buildPreview2.input.lrot);
						buildPreview2.input.lrot = Maths.SphericalRotation(buildPreview2.input.lpos.normalized, num57 + num56);
						buildPreview2.input.lrot2 = buildPreview2.input.lrot;
					}
				}
				if (buildPreview2.output == null || !IsPolePoint(buildPreview2.output.lpos) || buildPreview2.output.desc.slotPoses.Length <= buildPreview2.outputToSlot)
				{
					continue;
				}
				if (buildPreview2.output.desc.isBelt)
				{
					if (buildPreview2.output.output != null && buildPreview2.output.output.desc.isBelt)
					{
						if (IsPolePoint(buildPreview2.output.lpos))
						{
							buildPreview2.output.lrot = buildPreview2.output.output.lrot;
							buildPreview2.output.lrot2 = buildPreview2.output.output.lrot2;
						}
						if (IsPolePoint(buildPreview2.output.output.lpos))
						{
							buildPreview2.output.output.lrot = buildPreview2.output.lrot;
							buildPreview2.output.output.lrot2 = buildPreview2.output.lrot2;
						}
					}
					buildPreview2.lrot2 = buildPreview2.output.lrot * Quaternion.Euler(0f, 90f, 0f);
				}
				else
				{
					float num58 = Mathf.Sign(buildPreview2.output.lpos.y);
					Pose pose7 = buildPreview2.output.desc.slotPoses[buildPreview2.outputToSlot];
					Pose transformedBy6 = pose7.GetTransformedBy(new Pose(buildPreview2.output.lpos, buildPreview2.output.lrot));
					Pose pose8 = new Pose(buildPreview2.lpos, buildPreview2.lrot);
					float value4 = Vector3.Dot(-pose8.forward, transformedBy6.forward);
					float num59 = Mathf.Sign(Vector3.Dot(Vector3.Cross(rhs: Vector3.up * num58, lhs: -pose8.forward), transformedBy6.forward));
					float num60 = Mathf.Acos(Mathf.Clamp(value4, -1f, 1f)) / MathF.PI * 180f * num59;
					num60 = (float)Mathf.RoundToInt(num60 / 18f) * 18f;
					float num61 = Quaternion.Angle(Quaternion.LookRotation(Vector3.forward * num58, buildPreview2.output.lpos.normalized), buildPreview2.output.lrot);
					buildPreview2.output.lrot = Maths.SphericalRotation(buildPreview2.output.lpos.normalized, num61 + num60);
					buildPreview2.output.lrot2 = buildPreview2.output.lrot;
				}
			}
		}
	}

	public static void FindReformIdxInBannedCircle(Vector3 pos, float radius, int segment, int latitudeWidth, float planetRadius, PlatformSystem platform)
	{
		Vector3 normalized = pos.normalized;
		float num = radius * radius;
		int num2 = (int)(3f * radius);
		if (tmpIntHashSet == null)
		{
			tmpIntHashSet = new HashSet<int>(num2 * num2);
		}
		else
		{
			tmpIntHashSet.Clear();
		}
		float num3 = Mathf.Asin(normalized.y);
		float num4 = Mathf.Atan2(normalized.x, 0f - normalized.z);
		float num5 = num3 / (MathF.PI * 2f) * (float)segment;
		int num6 = PlatformSystem.DetermineLongitudeSegmentCount(Mathf.FloorToInt(Mathf.Abs(num5)), segment);
		float num7 = num4 / (MathF.PI * 2f) * (float)num6;
		float num8 = Mathf.Round(num5 * 10f);
		float num9 = Mathf.Round(num7 * 10f);
		float num10 = Mathf.Abs(num8);
		float num11 = Mathf.Abs(num9);
		int num12 = num2 % 2;
		if (num10 % 2f != (float)num12)
		{
			num5 = Mathf.Abs(num5);
			num10 = Mathf.FloorToInt(num5 * 10f);
			if (num10 % 2f != (float)num12)
			{
				num10 += 1f;
			}
		}
		num10 = ((num8 >= 0f) ? num10 : (0f - num10));
		if (num11 % 2f != (float)num12)
		{
			num7 = Mathf.Abs(num7);
			num11 = Mathf.FloorToInt(num7 * 10f);
			if (num11 % 2f != (float)num12)
			{
				num11 += 1f;
			}
		}
		num11 = ((num9 >= 0f) ? num11 : (0f - num11));
		int num13 = 1 - num2;
		int num14 = 1 - num2;
		int num15 = 0;
		float num16 = latitudeWidth / 10;
		for (int i = 0; i < num2 * num2; i++)
		{
			num15++;
			num5 = (num10 + (float)num13) / 10f;
			int num17 = num14;
			num7 = (num11 + (float)num14) / 10f;
			num14 += 2;
			if (num15 % num2 == 0)
			{
				num14 = 1 - num2;
				num13 += 2;
			}
			if (num5 >= num16 || num5 <= 0f - num16)
			{
				continue;
			}
			int num18 = PlatformSystem.DetermineLongitudeSegmentCount(Mathf.FloorToInt(Mathf.Abs(num5)), segment);
			if (num6 != num18)
			{
				num7 = (num11 * ((float)num18 / (float)num6) + (float)num17) / 10f;
			}
			num3 = num5 / (float)segment * (MathF.PI * 2f);
			num4 = num7 / (float)num18 * (MathF.PI * 2f);
			float num19 = Mathf.Cos(num3);
			if (!((new Vector3(num19 * Mathf.Sin(num4), Mathf.Sin(num3), num19 * (0f - Mathf.Cos(num4))) * planetRadius - pos).sqrMagnitude > num))
			{
				int reformIndexForSegment = platform.GetReformIndexForSegment(num5, num7);
				if (!tmpIntHashSet.Contains(reformIndexForSegment))
				{
					tmpIntHashSet.Add(reformIndexForSegment);
				}
			}
		}
	}

	public static Vector4 RecalculateRotateStartAndEndRad(float _yaw, int _areaWidth, int _areaHeight, float _startLng, float _startLat, float _lngRadGrid, float _latRadGrid, ref int curWidth, ref int curHeight)
	{
		int num = Mathf.FloorToInt(_yaw / 89.9f);
		int num2 = _areaWidth;
		int num3 = _areaHeight;
		if (num == 1)
		{
			num2 = _areaHeight;
			num3 = _areaWidth;
		}
		if (num == 2)
		{
			num2 = _areaWidth;
			num3 = _areaHeight;
		}
		if (num == 3)
		{
			num2 = _areaHeight;
			num3 = _areaWidth;
		}
		float num4 = ((num == 1 || num == 2) ? (-1f) : 1f);
		float num5 = ((num == 2 || num == 3) ? (-1f) : 1f);
		float num6 = _startLng + (float)(num2 - 1) * _lngRadGrid * num4;
		float num7 = _startLat + (float)(num3 - 1) * _latRadGrid * num5;
		if (num4 < 0f)
		{
			float num8 = _startLng;
			_startLng = num6;
			num6 = num8;
		}
		if (num5 < 0f)
		{
			float num9 = _startLat;
			_startLat = num7;
			num7 = num9;
		}
		curWidth = num2;
		curHeight = num3;
		return new Vector4(_startLng, _startLat, num6, num7);
	}

	public static Vector2 TransitionWidthAndHeight(float _yaw, float _width, float _height)
	{
		int num = Mathf.FloorToInt(_yaw / 89.9f);
		float x = _width;
		float y = _height;
		if (num == 1)
		{
			x = _height;
			y = _width;
		}
		if (num == 2)
		{
			x = _width;
			y = _height;
		}
		if (num == 3)
		{
			x = _height;
			y = _width;
		}
		return new Vector2(x, y);
	}

	public static int GenerateAreaGratBoxByBPData(BlueprintData _blueprintData, BPGratBox[] _areaGratBoxes, IntVector4[] _areaGratBoxConditions, Vector3[] _dots, int _dotsCursor, float _yaw, int _segmentCnt = 200)
	{
		int primaryAreaIdx = _blueprintData.primaryAreaIdx;
		BlueprintArea blueprintArea = _blueprintData.areas[primaryAreaIdx];
		_dotsCursor = ((_blueprintData.areas.Length > 1) ? 1 : _dotsCursor);
		float latitudeRadPerGrid = GetLatitudeRadPerGrid(_segmentCnt);
		int num = Mathf.FloorToInt(_yaw / 89.9f);
		float num2 = ((num == 1 || num == 2) ? (-1f) : 1f);
		float num3 = ((num == 2 || num == 3) ? (-1f) : 1f);
		for (int i = 0; i < _dotsCursor; i++)
		{
			float _longitude = 0f;
			float _latitude = 0f;
			Vector3 normalized = _dots[i].normalized;
			GetLongitudeLatitudeRad(normalized, ref _longitude, ref _latitude);
			float longitudeRadPerGrid = GetLongitudeRadPerGrid(normalized, _segmentCnt);
			int curWidth = blueprintArea.width;
			int curHeight = blueprintArea.height;
			Vector4 vector = RecalculateRotateStartAndEndRad(_yaw, blueprintArea.width, blueprintArea.height, _longitude, _latitude, longitudeRadPerGrid, latitudeRadPerGrid, ref curWidth, ref curHeight);
			_longitude = vector.x;
			_latitude = vector.y;
			float num4 = vector.z;
			float w = vector.w;
			int num5 = ((_dotsCursor > 1) ? i : primaryAreaIdx);
			_areaGratBoxConditions[num5] = Vector4.zero;
			_areaGratBoxConditions[num5].y += ((_latitude < -1.5712963f) ? 1 : 0);
			_areaGratBoxConditions[num5].y += ((_latitude > 1.5712963f) ? 1 : 0);
			_areaGratBoxConditions[num5].y += ((w < -1.5712963f) ? 1 : 0);
			_areaGratBoxConditions[num5].y += ((w > 1.5712963f) ? 1 : 0);
			_latitude = ((Math.Abs(_latitude) > MathF.PI / 2f) ? (MathF.PI / 2f * (float)Math.Sign(_latitude)) : _latitude);
			w = ((Math.Abs(w) > MathF.PI / 2f) ? (MathF.PI / 2f * (float)Math.Sign(w)) : w);
			if ((float)(curWidth - 1) * longitudeRadPerGrid > MathF.PI * 2f - longitudeRadPerGrid + 1E-05f)
			{
				num4 = _longitude + MathF.PI * 2f - longitudeRadPerGrid;
				_areaGratBoxConditions[num5].y++;
			}
			if (GetAreaCount(_latitude, w, _segmentCnt) > 1)
			{
				_areaGratBoxConditions[num5].x++;
			}
			_areaGratBoxes[num5].x = _longitude;
			_areaGratBoxes[num5].y = _latitude;
			_areaGratBoxes[num5].z = Mathf.Repeat(num4 + MathF.PI, MathF.PI * 2f) - MathF.PI;
			_areaGratBoxes[num5].w = w;
		}
		if (_dotsCursor > 1)
		{
			return _dotsCursor;
		}
		for (int j = 0; j < _blueprintData.areas.Length; j++)
		{
			int num6 = -1;
			if (j != primaryAreaIdx)
			{
				if (j < primaryAreaIdx)
				{
					num6 = primaryAreaIdx - j - 1;
				}
				if (j > primaryAreaIdx)
				{
					num6 = j;
				}
				BlueprintArea blueprintArea2 = _blueprintData.areas[num6];
				BlueprintArea obj = _blueprintData.areas[blueprintArea2.parentIndex];
				float num7 = ((num2 < 0f) ? _areaGratBoxes[blueprintArea2.parentIndex].z : _areaGratBoxes[blueprintArea2.parentIndex].x);
				float num8 = ((num3 < 0f) ? _areaGratBoxes[blueprintArea2.parentIndex].w : _areaGratBoxes[blueprintArea2.parentIndex].y);
				float longitudeRadPerGrid2 = GetLongitudeRadPerGrid(num8, _segmentCnt);
				float num9 = num8 + (float)blueprintArea2.anchorLocalOffsetY * latitudeRadPerGrid * num3;
				float longitudeRadPerGrid3 = GetLongitudeRadPerGrid(num9, _segmentCnt);
				float startLng = num7 + (float)blueprintArea2.tropicAnchor * longitudeRadPerGrid2 * num2 - (float)blueprintArea2.anchorLocalOffsetX * longitudeRadPerGrid3 * num2;
				int curWidth2 = blueprintArea2.width;
				int curHeight2 = blueprintArea2.height;
				Vector4 vector2 = RecalculateRotateStartAndEndRad(_yaw, blueprintArea2.width, blueprintArea2.height, startLng, num9, longitudeRadPerGrid3, latitudeRadPerGrid, ref curWidth2, ref curHeight2);
				startLng = vector2.x;
				num9 = vector2.y;
				float num10 = vector2.z;
				float w2 = vector2.w;
				_areaGratBoxConditions[num6] = Vector4.zero;
				_areaGratBoxConditions[num6].y += ((num9 < -1.5712963f) ? 1 : 0);
				_areaGratBoxConditions[num6].y += ((num9 > 1.5712963f) ? 1 : 0);
				_areaGratBoxConditions[num6].y += ((w2 < -1.5712963f) ? 1 : 0);
				_areaGratBoxConditions[num6].y += ((w2 > 1.5712963f) ? 1 : 0);
				num9 = ((Math.Abs(num9) > MathF.PI / 2f) ? (MathF.PI / 2f * (float)Math.Sign(num9)) : num9);
				w2 = ((Math.Abs(w2) > MathF.PI / 2f) ? (MathF.PI / 2f * (float)Math.Sign(w2)) : w2);
				if ((float)(curWidth2 - 1) * longitudeRadPerGrid3 > MathF.PI * 2f - longitudeRadPerGrid3 + 1E-05f)
				{
					num10 = startLng + MathF.PI * 2f - longitudeRadPerGrid3;
					_areaGratBoxConditions[num6].y++;
				}
				if (GetAreaCount(num9, w2, _segmentCnt) > 1)
				{
					_areaGratBoxConditions[num6].x++;
				}
				float num11 = startLng / longitudeRadPerGrid3;
				if (Mathf.Abs((float)Mathf.RoundToInt(num11) - num11) > 0.01f)
				{
					_areaGratBoxConditions[num6].z++;
				}
				int longitudeSegmentCount = GetLongitudeSegmentCount(num8, _segmentCnt);
				int longitudeSegmentCount2 = GetLongitudeSegmentCount(num9, _segmentCnt);
				if (Mathf.Abs((float)obj.areaSegments / (float)blueprintArea2.areaSegments - (float)longitudeSegmentCount / (float)longitudeSegmentCount2) > 0.0001f)
				{
					_areaGratBoxConditions[num6].w++;
				}
				_areaGratBoxes[num6].x = startLng;
				_areaGratBoxes[num6].y = num9;
				_areaGratBoxes[num6].z = Mathf.Repeat(num10 + MathF.PI, MathF.PI * 2f) - MathF.PI;
				_areaGratBoxes[num6].w = w2;
			}
		}
		return _blueprintData.areas.Length;
	}

	public static IntVector2 GetTropicAnchorOffset(Vector3 _localStartPos, Vector3 _parentStartPos, float _local_start_lng_rad, bool _longitudeDir, int _segmentCnt = 200)
	{
		GetLongitudeSegmentCount(_localStartPos, _segmentCnt);
		GetLongitudeSegmentCount(_parentStartPos, _segmentCnt);
		GetSnappedLongitudeGridIdx(_localStartPos, _segmentCnt);
		GetSnappedLongitudeGridIdx(_parentStartPos, _segmentCnt);
		float longitudeRadPerGrid = GetLongitudeRadPerGrid(_localStartPos, _segmentCnt);
		float snappedLongitudeRad = GetSnappedLongitudeRad(_parentStartPos, _segmentCnt);
		float longitudeRadPerGrid2 = GetLongitudeRadPerGrid(_parentStartPos, _segmentCnt);
		_local_start_lng_rad = Mathf.Repeat(_local_start_lng_rad + MathF.PI, MathF.PI * 2f) - MathF.PI;
		snappedLongitudeRad = Mathf.Repeat(snappedLongitudeRad + MathF.PI, MathF.PI * 2f) - MathF.PI;
		int num = 0;
		int num2 = 0;
		int num3 = 0;
		while (++num3 < 16)
		{
			float num4 = _local_start_lng_rad + (float)num * longitudeRadPerGrid;
			float num5 = snappedLongitudeRad + (float)num2 * longitudeRadPerGrid2;
			float num6 = Mathf.Abs(num5 - num4);
			float num7 = Mathf.Abs(MathF.PI * 2f - num6);
			if (num6 < 0.001f || num7 < 0.001f)
			{
				break;
			}
			bool flag = num7 < num6;
			if (_longitudeDir)
			{
				if (flag ^ (num5 > num4))
				{
					num++;
				}
				else
				{
					num2++;
				}
			}
			else if (flag ^ (num5 < num4))
			{
				num--;
			}
			else
			{
				num2--;
			}
		}
		return new IntVector2(num, num2);
	}

	public static void SnapTropic(PlayerAction_Build _actionBuild, BlueprintData _blueprintData, Vector3[] _dots, int _dotsCursor, float _yaw, int _segmentCnt = 200)
	{
		if (_blueprintData.areas.Length <= 1)
		{
			return;
		}
		int num = Mathf.FloorToInt(_yaw / 89.9f);
		int num2 = ((num != 2 && num != 3) ? 1 : (-1));
		BlueprintArea blueprintArea = _blueprintData.areas[_blueprintData.primaryAreaIdx];
		BlueprintArea blueprintArea2 = ((_blueprintData.primaryAreaIdx == _blueprintData.areas.Length - 1) ? _blueprintData.areas[_blueprintData.primaryAreaIdx - 1] : _blueprintData.areas[_blueprintData.primaryAreaIdx + 1]);
		Vector3 vector = _dots[0];
		Vector3 normalized = vector.normalized;
		float longitudeRad = GetLongitudeRad(normalized);
		float latitudeRad = GetLatitudeRad(normalized);
		int snappedLatitudeGridIdx = GetSnappedLatitudeGridIdx(latitudeRad, _segmentCnt);
		int num3 = ((_blueprintData.primaryAreaIdx == _blueprintData.areas.Length - 1) ? (snappedLatitudeGridIdx - blueprintArea.height * num2) : (snappedLatitudeGridIdx + blueprintArea.height * num2));
		int num4 = 0;
		bool flag = false;
		int longitudeSegCnt = 0;
		int num5 = 0;
		for (int i = 0; i < _blueprintData.areas.Length; i++)
		{
			num5 += _blueprintData.areas[i].height;
		}
		int num6 = -Math.Max(num5 / 2, 6);
		int num7 = Math.Max(num5 / 2, 6);
		for (int j = num6; j <= num7; j++)
		{
			int num8 = ((_blueprintData.primaryAreaIdx == _blueprintData.areas.Length - 1) ? (snappedLatitudeGridIdx + j) : (num3 + j));
			int latitudeGridIdx = ((snappedLatitudeGridIdx > num3) ? (num8 + 1) : (num8 - 1));
			int longitudeSegmentCount = GetLongitudeSegmentCount(num8, _segmentCnt);
			int longitudeSegmentCount2 = GetLongitudeSegmentCount(latitudeGridIdx, _segmentCnt);
			if (longitudeSegmentCount == longitudeSegmentCount2)
			{
				continue;
			}
			if (_blueprintData.areas.Length == 2 && blueprintArea2.areaSegments > 4)
			{
				if (Mathf.Abs((float)blueprintArea.areaSegments / (float)blueprintArea2.areaSegments - (float)longitudeSegmentCount2 / (float)longitudeSegmentCount) > 0.0001f)
				{
					continue;
				}
			}
			else if (blueprintArea.areaSegments != longitudeSegmentCount2 || blueprintArea2.areaSegments != longitudeSegmentCount)
			{
				continue;
			}
			longitudeSegCnt = longitudeSegmentCount2;
			num4 = ((_blueprintData.primaryAreaIdx == _blueprintData.areas.Length - 1) ? (j + num2) : j);
			flag = true;
			break;
		}
		if (flag)
		{
			float latitudeRadPerGrid = GetLatitudeRadPerGrid(_segmentCnt);
			float magnitude = vector.magnitude;
			int _lng_offset = 0;
			float longitudeRadPerGrid = GetLongitudeRadPerGrid(longitudeSegCnt, _segmentCnt);
			float longitudeRadPerGrid2 = GetLongitudeRadPerGrid(latitudeRad + (float)num4 * latitudeRadPerGrid, _segmentCnt);
			longitudeRad = (float)Mathf.RoundToInt(longitudeRad / longitudeRadPerGrid2) * longitudeRadPerGrid2;
			SnapLongitude(_blueprintData, GetDir(longitudeRad, latitudeRad + (float)num4 * latitudeRadPerGrid), _yaw, ref _lng_offset, _segmentCnt);
			if (num != 1)
			{
				_ = 2;
			}
			float num9 = longitudeRad;
			float num10 = latitudeRad;
			num9 += (float)_lng_offset * longitudeRadPerGrid;
			num10 += (float)num4 * latitudeRadPerGrid;
			vector = _actionBuild.planetAux.Snap(GetDir(num9, num10) * magnitude, onTerrain: true);
			Vector3 normalized2 = vector.normalized;
			float num11 = GetLongitudeRad(normalized2) - num9;
			float num12 = GetLatitudeRad(normalized2) - num10;
			_dots[0] = vector;
			for (int k = 1; k < _dotsCursor; k++)
			{
				float _longitude = 0f;
				float _latitude = 0f;
				GetLongitudeLatitudeRad(_dots[k].normalized, ref _longitude, ref _latitude);
				_longitude += num11;
				_latitude += num12;
				_dots[k] = GetDir(num9, num10) * magnitude;
			}
		}
	}

	public static bool SnapLongitude(BlueprintData _blueprint, Vector3 _cursor, float _yaw, ref int _lng_offset, int _segmentCnt = 200)
	{
		Vector4[] array = new Vector4[_blueprint.areas.Length];
		int primaryAreaIdx = _blueprint.primaryAreaIdx;
		BlueprintArea blueprintArea = _blueprint.areas[primaryAreaIdx];
		float latitudeRadPerGrid = GetLatitudeRadPerGrid(_segmentCnt);
		int num = Mathf.FloorToInt(_yaw / 89.9f);
		float num2 = ((num == 1 || num == 2) ? (-1f) : 1f);
		float num3 = ((num == 2 || num == 3) ? (-1f) : 1f);
		Vector3 normalized = _cursor.normalized;
		float _longitude = 0f;
		float _latitude = 0f;
		GetLongitudeLatitudeRad(normalized, ref _longitude, ref _latitude);
		for (int i = 0; i < 160; i++)
		{
			int num4 = ((i % 2 == 1) ? (-(i / 2) - 1) : (i / 2));
			float longitudeRadPerGrid = GetLongitudeRadPerGrid(_latitude, _segmentCnt);
			float num5 = _longitude + (float)num4 * longitudeRadPerGrid;
			float num6 = _latitude;
			Vector3 dir = GetDir(num5, num6);
			num6 = ((Math.Abs(num6) > MathF.PI / 2f) ? (MathF.PI / 2f * (float)Math.Sign(num6)) : num6);
			float longitudeRadPerGrid2 = GetLongitudeRadPerGrid(dir, _segmentCnt);
			int curWidth = blueprintArea.width;
			int curHeight = blueprintArea.height;
			Vector4 vector = RecalculateRotateStartAndEndRad(_yaw, blueprintArea.width, blueprintArea.height, num5, num6, longitudeRadPerGrid2, latitudeRadPerGrid, ref curWidth, ref curHeight);
			num5 = vector.x;
			num6 = vector.y;
			float num7 = vector.z;
			float w = vector.w;
			if ((float)(curWidth - 1) * longitudeRadPerGrid2 > MathF.PI * 2f - longitudeRadPerGrid2 + 1E-05f)
			{
				num7 = num5 + MathF.PI * 2f - longitudeRadPerGrid2;
			}
			array[primaryAreaIdx].x = num5;
			array[primaryAreaIdx].y = num6;
			array[primaryAreaIdx].z = Mathf.Repeat(num7 + MathF.PI, MathF.PI * 2f) - MathF.PI;
			array[primaryAreaIdx].w = w;
			bool flag = true;
			for (int j = 0; j < _blueprint.areas.Length; j++)
			{
				int num8 = -1;
				if (j != primaryAreaIdx)
				{
					if (j < primaryAreaIdx)
					{
						num8 = primaryAreaIdx - j - 1;
					}
					if (j > primaryAreaIdx)
					{
						num8 = j;
					}
					BlueprintArea blueprintArea2 = _blueprint.areas[num8];
					float num9 = ((num2 < 0f) ? array[blueprintArea2.parentIndex].z : array[blueprintArea2.parentIndex].x);
					float num10 = ((num3 < 0f) ? array[blueprintArea2.parentIndex].w : array[blueprintArea2.parentIndex].y);
					float longitudeRadPerGrid3 = GetLongitudeRadPerGrid(num10, _segmentCnt);
					float num11 = num10 + (float)blueprintArea2.anchorLocalOffsetY * latitudeRadPerGrid * num3;
					float longitudeRadPerGrid4 = GetLongitudeRadPerGrid(num11, _segmentCnt);
					float startLng = num9 + (float)blueprintArea2.tropicAnchor * longitudeRadPerGrid3 * num2 - (float)blueprintArea2.anchorLocalOffsetX * longitudeRadPerGrid4 * num2;
					num11 = ((Math.Abs(num11) > MathF.PI / 2f) ? (MathF.PI / 2f * (float)Math.Sign(num11)) : num11);
					int curWidth2 = blueprintArea2.width;
					int curHeight2 = blueprintArea2.height;
					Vector4 vector2 = RecalculateRotateStartAndEndRad(_yaw, blueprintArea2.width, blueprintArea2.height, startLng, num11, longitudeRadPerGrid4, latitudeRadPerGrid, ref curWidth2, ref curHeight2);
					startLng = vector2.x;
					num11 = vector2.y;
					float num12 = vector2.z;
					float w2 = vector2.w;
					if ((float)(curWidth2 - 1) * longitudeRadPerGrid4 > MathF.PI * 2f - longitudeRadPerGrid4 + 1E-05f)
					{
						num12 = startLng + MathF.PI * 2f - longitudeRadPerGrid4;
					}
					array[num8].x = startLng;
					array[num8].y = num11;
					array[num8].z = Mathf.Repeat(num12 + MathF.PI, MathF.PI * 2f) - MathF.PI;
					array[num8].w = w2;
					float num13 = array[num8].x / longitudeRadPerGrid4;
					if (Mathf.Abs((float)Mathf.RoundToInt(num13) - num13) > 0.02f)
					{
						flag = false;
						break;
					}
				}
			}
			if (flag)
			{
				_lng_offset = num4;
				return true;
			}
		}
		return false;
	}
}
