using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using UnityEngine;

public class BlueprintData
{
	public DateTime time;

	public string gameVersion;

	public string shortDesc;

	public string author;

	public string customVersion;

	public string externalFields;

	public string desc;

	public EIconLayout layout;

	public int icon0;

	public int icon1;

	public int icon2;

	public int icon3;

	public int icon4;

	public int cursorOffset_x;

	public int cursorOffset_y;

	public int cursorTargetArea;

	public int dragBoxSize_x;

	public int dragBoxSize_y;

	public int primaryAreaIdx;

	public BlueprintArea[] areas;

	public BlueprintBuilding[] buildings;

	public BPReformData reformData;

	private int Version;

	private int Patch;

	public const int PATCH_POLE_AREA_BUG = 1;

	public const int CURRENT_PATCH = 1;

	private List<BlueprintBuilding> _tmp_buidings = new List<BlueprintBuilding>();

	private List<BlueprintBuilding> _del_buidings = new List<BlueprintBuilding>();

	private const int kMaxHeaderLength = 32768;

	public bool isValid
	{
		get
		{
			if (primaryAreaIdx < 0)
			{
				return false;
			}
			if (buildings == null || areas == null)
			{
				return false;
			}
			if (areas.Length == 0)
			{
				return false;
			}
			return true;
		}
	}

	public bool isEmpty
	{
		get
		{
			if (buildings == null || buildings.Length == 0)
			{
				if (reformData.rects != null)
				{
					return reformData.rects.Length == 0;
				}
				return true;
			}
			return false;
		}
	}

	public string headerStr
	{
		get
		{
			string[] array = new string[27];
			array[0] = "BLUEPRINT:1,";
			int num = (int)layout;
			array[1] = num.ToString();
			array[2] = ",";
			array[3] = icon0.ToString();
			array[4] = ",";
			array[5] = icon1.ToString();
			array[6] = ",";
			array[7] = icon2.ToString();
			array[8] = ",";
			array[9] = icon3.ToString();
			array[10] = ",";
			array[11] = icon4.ToString();
			array[12] = ",0,";
			array[13] = time.Ticks.ToString();
			array[14] = ",";
			array[15] = gameVersion;
			array[16] = ",";
			array[17] = shortDesc.Escape();
			array[18] = ",";
			array[19] = author.Escape();
			array[20] = ",";
			array[21] = customVersion.Escape();
			array[22] = ",";
			array[23] = externalFields.Escape();
			array[24] = ",";
			array[25] = desc.Escape();
			array[26] = "\"";
			return string.Concat(array);
		}
	}

	public static bool IsNullOrEmpty(BlueprintData blueprint)
	{
		if (blueprint != null && blueprint.isValid)
		{
			if (blueprint.buildings.Length == 0)
			{
				return blueprint.reformData.rects.Length == 0;
			}
			return false;
		}
		return true;
	}

	public static BlueprintData CreateNew()
	{
		BlueprintData blueprintData = new BlueprintData();
		blueprintData.ResetAsEmpty();
		return blueprintData;
	}

	public static BlueprintData CreateNew(string _str64Data)
	{
		BlueprintData blueprintData = new BlueprintData(_str64Data);
		if (blueprintData.isValid)
		{
			return blueprintData;
		}
		return null;
	}

	public static BlueprintData CreateFromFile(string _fileName)
	{
		BlueprintData blueprintData = new BlueprintData();
		if (blueprintData.LoadBlueprintData(_fileName) == BlueprintDataIOError.OK && blueprintData.isValid)
		{
			return blueprintData;
		}
		return null;
	}

	public static string GenerateNewFileName(string path)
	{
		if (string.IsNullOrEmpty(path))
		{
			path = GameConfig.blueprintFolder;
		}
		return CommonUtils.NewFileName01(path, "新的蓝图".Translate(), ".txt");
	}

	public static string GenerateNewFolderName(string path)
	{
		if (string.IsNullOrEmpty(path))
		{
			path = GameConfig.blueprintFolder;
		}
		path += "新的蓝图集".Translate();
		return CommonUtils.NewFilePath(path);
	}

	public BlueprintData()
	{
		Reset();
	}

	private BlueprintData(string _str64Data)
	{
		if (ContentFromBase64String(_str64Data) != BlueprintDataIOError.OK)
		{
			Reset();
		}
	}

	public void Reset()
	{
		time = default(DateTime);
		gameVersion = "";
		shortDesc = "";
		author = "";
		customVersion = "";
		externalFields = "";
		desc = "";
		layout = EIconLayout.None;
		icon0 = 0;
		icon1 = 0;
		icon2 = 0;
		icon3 = 0;
		icon4 = 0;
		cursorOffset_x = 0;
		cursorOffset_y = 0;
		dragBoxSize_x = 1;
		dragBoxSize_y = 1;
		cursorTargetArea = 0;
		primaryAreaIdx = -1;
		areas = null;
		buildings = null;
		if (reformData != null)
		{
			reformData.Free();
			reformData = null;
		}
	}

	public void ResetAsEmpty()
	{
		time = DateTime.Now;
		gameVersion = GameConfig.gameVersion.ToFullString();
		shortDesc = "新的蓝图".Translate();
		desc = "";
		layout = EIconLayout.OneIcon;
		icon0 = 0;
		icon1 = 0;
		icon2 = 0;
		icon3 = 0;
		icon4 = 0;
		cursorOffset_x = 0;
		cursorOffset_y = 0;
		dragBoxSize_x = 1;
		dragBoxSize_y = 1;
		cursorTargetArea = 0;
		primaryAreaIdx = 0;
		areas = new BlueprintArea[1];
		areas[0] = new BlueprintArea();
		areas[0].index = 0;
		areas[0].parentIndex = -1;
		areas[0].tropicAnchor = 0;
		areas[0].areaSegments = 200;
		areas[0].anchorLocalOffsetX = 0;
		areas[0].anchorLocalOffsetY = 0;
		areas[0].width = 1;
		areas[0].height = 1;
		buildings = new BlueprintBuilding[0];
		reformData = new BPReformData();
	}

	public void ResetContentAsEmpty()
	{
		cursorOffset_x = 0;
		cursorOffset_y = 0;
		dragBoxSize_x = 1;
		dragBoxSize_y = 1;
		cursorTargetArea = 0;
		primaryAreaIdx = 0;
		areas = new BlueprintArea[1];
		areas[0] = new BlueprintArea();
		areas[0].index = 0;
		areas[0].parentIndex = -1;
		areas[0].tropicAnchor = 0;
		areas[0].areaSegments = 200;
		areas[0].anchorLocalOffsetX = 0;
		areas[0].anchorLocalOffsetY = 0;
		areas[0].width = 1;
		areas[0].height = 1;
		buildings = new BlueprintBuilding[0];
		reformData = new BPReformData();
	}

	public BlueprintData Clone()
	{
		string str64Data = ToBase64String();
		BlueprintData blueprintData = new BlueprintData();
		blueprintData.FromBase64String(str64Data);
		if (blueprintData.isValid)
		{
			return blueprintData;
		}
		return null;
	}

	public void Free()
	{
		if (areas != null)
		{
			for (int i = 0; i < areas.Length; i++)
			{
				areas[i] = null;
			}
		}
		Reset();
	}

	public void RemoveBuildings(int _itemId)
	{
		_tmp_buidings.Clear();
		_del_buidings.Clear();
		_tmp_buidings.AddRange(buildings);
		for (int i = 0; i < _tmp_buidings.Count; i++)
		{
			if (_tmp_buidings[i].itemId == _itemId)
			{
				BlueprintBuilding item = _tmp_buidings[i];
				_tmp_buidings.RemoveAt(i);
				_del_buidings.Add(item);
				i--;
			}
		}
		for (int j = 0; j < _tmp_buidings.Count; j++)
		{
			PrefabDesc prefabDesc = LDB.models.Select(_tmp_buidings[j].modelIndex).prefabDesc;
			if (prefabDesc.isInserter)
			{
				if ((_tmp_buidings[j].inputObj == null || _del_buidings.Contains(_tmp_buidings[j].inputObj)) && (_tmp_buidings[j].outputObj == null || _del_buidings.Contains(_tmp_buidings[j].outputObj)))
				{
					BlueprintBuilding item2 = _tmp_buidings[j];
					_tmp_buidings.RemoveAt(j);
					_del_buidings.Add(item2);
					j--;
				}
			}
			else if (prefabDesc.isBelt)
			{
				if (_del_buidings.Contains(_tmp_buidings[j].inputObj) && !LDB.models.Select(_tmp_buidings[j].inputObj.modelIndex).prefabDesc.isBelt)
				{
					BlueprintBuilding item3 = _tmp_buidings[j];
					_tmp_buidings.RemoveAt(j);
					_del_buidings.Add(item3);
					j--;
				}
				else if (_del_buidings.Contains(_tmp_buidings[j].outputObj) && !LDB.models.Select(_tmp_buidings[j].outputObj.modelIndex).prefabDesc.isBelt)
				{
					BlueprintBuilding item4 = _tmp_buidings[j];
					_tmp_buidings.RemoveAt(j);
					_del_buidings.Add(item4);
					j--;
				}
			}
		}
		for (int k = 0; k < _tmp_buidings.Count; k++)
		{
			if (_del_buidings.Contains(_tmp_buidings[k].inputObj))
			{
				_tmp_buidings[k].inputObj = null;
			}
			if (_del_buidings.Contains(_tmp_buidings[k].outputObj))
			{
				_tmp_buidings[k].outputObj = null;
			}
			_tmp_buidings[k].index = k;
		}
		buildings = _tmp_buidings.ToArray();
		_tmp_buidings.Clear();
		_del_buidings.Clear();
	}

	public void RemoveReforms(int _type)
	{
		if (reformData?.rects == null)
		{
			return;
		}
		int num = reformData.rects.Length;
		ref BPReformRect[] rects = ref reformData.rects;
		bool flag = _type != 7;
		int newSize = 0;
		for (int i = 0; i < num; i++)
		{
			bool flag2 = rects[i].data >> 5 == 7;
			if (flag == flag2)
			{
				rects[newSize++] = rects[i];
			}
		}
		Array.Resize(ref reformData.rects, newSize);
	}

	public void ClearReforms()
	{
		if (reformData?.rects != null)
		{
			reformData.rects = new BPReformRect[0];
		}
	}

	public void CheckBuildingData()
	{
		int num = 0;
		BlueprintBuilding[] array = new BlueprintBuilding[buildings.Length];
		for (int i = 0; i < buildings.Length; i++)
		{
			if (buildings[i].index == i)
			{
				array[num] = buildings[i];
				num++;
			}
			else
			{
				buildings[i].index = -1;
			}
		}
		if (num != buildings.Length)
		{
			for (int j = 0; j < buildings.Length; j++)
			{
				if (buildings[j].index == j)
				{
					if (buildings[j].outputObj != null && buildings[j].outputObj.index < 0)
					{
						buildings[j].outputObj = null;
					}
					if (buildings[j].inputObj != null && buildings[j].inputObj.index < 0)
					{
						buildings[j].inputObj = null;
					}
				}
			}
			buildings = null;
			buildings = new BlueprintBuilding[num];
			for (int k = 0; k < num; k++)
			{
				buildings[k] = array[k];
				buildings[k].index = k;
			}
		}
		array = null;
	}

	public bool SaveBlueprintData(string _fileName)
	{
		if (!isValid)
		{
			return false;
		}
		try
		{
			string fullName = new FileInfo(_fileName).Directory.FullName;
			if (!Directory.Exists(fullName))
			{
				Directory.CreateDirectory(fullName);
			}
			File.WriteAllText(_fileName, ToBase64String(), Encoding.ASCII);
			return true;
		}
		catch
		{
			return false;
		}
	}

	public BlueprintDataIOError LoadBlueprintData(string _fileName)
	{
		string text = null;
		try
		{
			text = File.ReadAllText(_fileName, Encoding.ASCII);
		}
		catch
		{
			Reset();
			return BlueprintDataIOError.FileIOError;
		}
		try
		{
			BlueprintDataIOError num = FromBase64String(text);
			if (num != BlueprintDataIOError.OK)
			{
				Reset();
			}
			return num;
		}
		catch
		{
			Reset();
			return BlueprintDataIOError.DataCorruption;
		}
	}

	public BlueprintDataIOError LoadHeader(string _fileName)
	{
		if (File.Exists(_fileName))
		{
			try
			{
				StringBuilder stringBuilder = new StringBuilder(128);
				using (FileStream fileStream = new FileStream(_fileName, FileMode.Open, FileAccess.Read))
				{
					using BinaryReader binaryReader = new BinaryReader(fileStream);
					int num = (int)((fileStream.Length < 32768) ? fileStream.Length : 32768);
					char[] value = binaryReader.ReadChars(28);
					stringBuilder.Append(value);
					for (int i = 0; i < num; i++)
					{
						char c = binaryReader.ReadChar();
						stringBuilder.Append(c);
						if (c == '"')
						{
							break;
						}
					}
				}
				return HeaderFromBase64String(stringBuilder.ToString());
			}
			catch
			{
				Reset();
				return BlueprintDataIOError.FileIOError;
			}
		}
		Reset();
		return BlueprintDataIOError.FileIOError;
	}

	public BlueprintDataIOError HeaderFromBase64String(string contentStr)
	{
		Reset();
		if (contentStr.Length < 28)
		{
			Reset();
			return BlueprintDataIOError.HeaderDataError;
		}
		if (contentStr[0] != 'B' || contentStr[1] != 'L' || contentStr[2] != 'U' || contentStr[3] != 'E' || contentStr[4] != 'P' || contentStr[5] != 'R' || contentStr[6] != 'I' || contentStr[7] != 'N' || contentStr[8] != 'T' || contentStr[9] != ':')
		{
			Reset();
			return BlueprintDataIOError.HeaderDataError;
		}
		try
		{
			int num = Math.Min(contentStr.Length, 32768);
			for (int i = 28; i < num; i++)
			{
				if (contentStr[i] != '"')
				{
					continue;
				}
				string[] array = contentStr.Substring(10, i - 10).Split(',');
				int num2 = array.Length;
				if (num2 < 12)
				{
					return BlueprintDataIOError.HeaderDataError;
				}
				array[0].ToInt(out var o);
				array[1].ToInt(out var o2);
				array[2].ToInt(out icon0);
				array[3].ToInt(out icon1);
				array[4].ToInt(out icon2);
				array[5].ToInt(out icon3);
				array[6].ToInt(out icon4);
				array[8].ToLong(out var o3);
				gameVersion = array[9];
				shortDesc = Validate(array[10].Unescape());
				if (o >= 1)
				{
					if (num2 < 15)
					{
						return BlueprintDataIOError.HeaderDataError;
					}
					author = Validate(array[11].Unescape());
					customVersion = Validate(array[12].Unescape());
					externalFields = Validate(array[13].Unescape());
					desc = array[14].Unescape();
				}
				else
				{
					author = "";
					customVersion = "";
					externalFields = "";
					desc = array[11].Unescape();
				}
				layout = (EIconLayout)o2;
				time = new DateTime(o3);
				return BlueprintDataIOError.OK;
			}
			Reset();
			return BlueprintDataIOError.HeaderDataError;
		}
		catch
		{
			Reset();
			return BlueprintDataIOError.HeaderDataError;
		}
	}

	public BlueprintDataIOError CheckSignature(string _str64Data)
	{
		int num = Math.Max(_str64Data.Length - 36, 0);
		for (int num2 = _str64Data.Length - 1; num2 >= num; num2--)
		{
			if (_str64Data[num2] == '"')
			{
				if (_str64Data.Length - 1 - num2 < 32)
				{
					break;
				}
				if (MD5F.Compute(_str64Data.Substring(0, num2)).Equals(_str64Data.Substring(num2 + 1, 32), StringComparison.Ordinal))
				{
					return BlueprintDataIOError.OK;
				}
				return BlueprintDataIOError.MD5CannotMatch;
			}
		}
		return BlueprintDataIOError.DataCorruption;
	}

	public BlueprintDataIOError ContentFromBase64String(string strData)
	{
		try
		{
			int num = -1;
			int num2 = -1;
			for (int i = 0; i < strData.Length; i++)
			{
				if (strData[i] == '"')
				{
					num = i;
					break;
				}
			}
			if (num < 0)
			{
				return BlueprintDataIOError.DataCorruption;
			}
			for (int num3 = strData.Length - 1; num3 >= 0; num3--)
			{
				if (strData[num3] == '"')
				{
					num2 = num3;
					break;
				}
			}
			if (num2 < num + 32)
			{
				return BlueprintDataIOError.DataCorruption;
			}
			using (MemoryStream stream = new MemoryStream(Convert.FromBase64String(strData.Substring(num + 1, num2 - num - 1))))
			{
				using MemoryStream memoryStream = new MemoryStream();
				using (GZipStream gZipStream = new GZipStream(stream, CompressionMode.Decompress))
				{
					gZipStream.CopyTo(memoryStream);
				}
				memoryStream.Position = 0L;
				using BinaryReader r = new BinaryReader(memoryStream);
				Import(r);
			}
			return BlueprintDataIOError.OK;
		}
		catch (Exception ex)
		{
			Debug.LogError("Load Blueprint Error: \r\n" + ex.ToString().Replace("Exception", "Excption"));
			return BlueprintDataIOError.DataCorruption;
		}
	}

	public string ToBase64String()
	{
		try
		{
			StringBuilder stringBuilder = new StringBuilder(1024);
			using MemoryStream memoryStream = new MemoryStream();
			using BinaryWriter w = new BinaryWriter(memoryStream);
			Export(w);
			memoryStream.Position = 0L;
			using MemoryStream memoryStream2 = new MemoryStream();
			using (GZipStream destination = new GZipStream(memoryStream2, CompressionMode.Compress))
			{
				memoryStream.CopyTo(destination);
			}
			byte[] inArray = memoryStream2.ToArray();
			stringBuilder.Append(headerStr);
			stringBuilder.Append(Convert.ToBase64String(inArray));
			string value = MD5F.Compute(stringBuilder.ToString());
			stringBuilder.Append("\"");
			stringBuilder.Append(value);
			return stringBuilder.ToString();
		}
		catch (Exception ex)
		{
			Debug.LogError(ex.ToString().Replace("Exception", "Excption"));
		}
		return "";
	}

	public StringBuilder ToBase64StringBuilder()
	{
		try
		{
			StringBuilder stringBuilder = new StringBuilder(1024);
			using MemoryStream memoryStream = new MemoryStream();
			using BinaryWriter w = new BinaryWriter(memoryStream);
			Export(w);
			memoryStream.Position = 0L;
			using MemoryStream memoryStream2 = new MemoryStream();
			using (GZipStream destination = new GZipStream(memoryStream2, CompressionMode.Compress))
			{
				memoryStream.CopyTo(destination);
			}
			byte[] inArray = memoryStream2.ToArray();
			stringBuilder.Append(headerStr);
			stringBuilder.Append(Convert.ToBase64String(inArray));
			string value = MD5F.Compute(stringBuilder.ToString());
			stringBuilder.Append("\"");
			stringBuilder.Append(value);
			return stringBuilder;
		}
		catch (Exception ex)
		{
			Debug.LogError(ex.ToString().Replace("Exception", "Excption"));
		}
		return null;
	}

	public BlueprintDataIOError FromBase64String(string str64Data)
	{
		if (string.IsNullOrEmpty(str64Data))
		{
			return BlueprintDataIOError.DataCorruption;
		}
		BlueprintDataIOError blueprintDataIOError = HeaderFromBase64String(str64Data);
		if (blueprintDataIOError != BlueprintDataIOError.OK)
		{
			Reset();
			return blueprintDataIOError;
		}
		BlueprintDataIOError blueprintDataIOError2 = CheckSignature(str64Data);
		if (blueprintDataIOError2 != BlueprintDataIOError.OK)
		{
			Reset();
			return blueprintDataIOError2;
		}
		BlueprintDataIOError blueprintDataIOError3 = ContentFromBase64String(str64Data);
		if (blueprintDataIOError3 != BlueprintDataIOError.OK)
		{
			Reset();
			return blueprintDataIOError3;
		}
		return BlueprintDataIOError.OK;
	}

	public void Import(BinaryReader r)
	{
		Version = r.ReadInt32();
		cursorOffset_x = r.ReadInt32();
		cursorOffset_y = r.ReadInt32();
		cursorTargetArea = r.ReadInt32();
		dragBoxSize_x = r.ReadInt32();
		dragBoxSize_y = r.ReadInt32();
		primaryAreaIdx = r.ReadInt32();
		int num = r.ReadByte();
		if (num < 0 || num > 64 || primaryAreaIdx < -1 || primaryAreaIdx > num)
		{
			throw new Exception("Corrupt Data");
		}
		areas = new BlueprintArea[num];
		for (int i = 0; i < num; i++)
		{
			areas[i] = new BlueprintArea();
			areas[i].Import(r);
		}
		int num2 = r.ReadInt32();
		if (num2 < 0 || num2 > 1048576)
		{
			throw new Exception("Corrupt Data");
		}
		buildings = new BlueprintBuilding[num2];
		for (int j = 0; j < num2; j++)
		{
			buildings[j] = new BlueprintBuilding();
			buildings[j].Import(r);
		}
		for (int k = 0; k < num2; k++)
		{
			if (buildings[k].outputObj == null && buildings[k].tempOutputObjIdx >= 0)
			{
				buildings[k].outputObj = buildings[buildings[k].tempOutputObjIdx];
			}
			if (buildings[k].inputObj == null && buildings[k].tempInputObjIdx >= 0)
			{
				buildings[k].inputObj = buildings[buildings[k].tempInputObjIdx];
			}
		}
		reformData = new BPReformData();
		if (Version >= 2)
		{
			Patch = r.ReadInt32();
			if (r.ReadByte() != 0)
			{
				reformData.Import(r);
			}
		}
		else
		{
			Patch = Version;
		}
		DataRepair();
	}

	public void Export(BinaryWriter w)
	{
		Version = 2;
		w.Write(Version);
		w.Write(cursorOffset_x);
		w.Write(cursorOffset_y);
		w.Write(cursorTargetArea);
		w.Write(dragBoxSize_x);
		w.Write(dragBoxSize_y);
		w.Write(primaryAreaIdx);
		int num = ((areas != null) ? areas.Length : 0);
		w.Write((byte)num);
		for (int i = 0; i < num; i++)
		{
			areas[i].Export(w);
		}
		int num2 = ((buildings != null) ? buildings.Length : 0);
		w.Write(num2);
		for (int j = 0; j < num2; j++)
		{
			buildings[j].Export(w);
		}
		Patch = 1;
		w.Write(Patch);
		if (reformData != null)
		{
			BPReformRect[] rects = reformData.rects;
			if (rects != null && rects.Length != 0)
			{
				w.Write((byte)1);
				reformData.Export(w);
				return;
			}
		}
		w.Write((byte)0);
	}

	public void DataRepair()
	{
		int num = areas.Length;
		if (Version < 1 && num > 0 && ((areas[0].areaSegments == 4 && areas[0].anchorLocalOffsetX == 17) || (areas[num - 1].areaSegments == 4 && areas[num - 1].anchorLocalOffsetX == 17)))
		{
			for (int i = 0; i < num; i++)
			{
				areas[i].anchorLocalOffsetX = 0;
			}
		}
	}

	public string ExternalFieldEscape(string s)
	{
		StringBuilder stringBuilder = new StringBuilder((s.Length + 5) / 2 * 3);
		for (int i = 0; i < s.Length; i++)
		{
			switch (s[i])
			{
			case '\\':
				stringBuilder.Append("\\\\");
				break;
			case ';':
				stringBuilder.Append("\\b");
				break;
			case ':':
				stringBuilder.Append("\\c");
				break;
			default:
				stringBuilder.Append(s[i]);
				break;
			}
		}
		return stringBuilder.ToString();
	}

	public string ExternalFieldUnescape(string s)
	{
		StringBuilder stringBuilder = new StringBuilder(s.Length);
		for (int i = 0; i < s.Length; i++)
		{
			if (s[i] == '\\' && i < s.Length - 1)
			{
				i++;
				switch (s[i])
				{
				case '\\':
					stringBuilder.Append("\\");
					break;
				case 'b':
					stringBuilder.Append(";");
					break;
				case 'c':
					stringBuilder.Append(":");
					break;
				default:
					stringBuilder.Append("\\");
					stringBuilder.Append(s[i]);
					break;
				}
			}
			else
			{
				stringBuilder.Append(s[i]);
			}
		}
		return stringBuilder.ToString();
	}

	public static string Validate(string s)
	{
		if (string.IsNullOrEmpty(s))
		{
			return s;
		}
		bool flag = false;
		foreach (char c in s)
		{
			if (c == '\n' || c == '\r' || c == '\t' || c == '\u2028' || c == '\u2029')
			{
				flag = true;
				break;
			}
		}
		if (!flag)
		{
			return s;
		}
		StringBuilder stringBuilder = new StringBuilder(s.Length);
		foreach (char c2 in s)
		{
			if (c2 != '\n' && c2 != '\r' && c2 != '\t' && c2 != '\u2028' && c2 != '\u2029')
			{
				stringBuilder.Append(c2);
			}
		}
		return stringBuilder.ToString();
	}
}
