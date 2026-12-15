using System;
using System.Globalization;

namespace Graves;

public class GraveData
{
	public const string Prefix = "GRAVE|";

	public const int MaxNote = 140;

	public const int MaxOwner = 40;

	public bool Listed = true;

	public long DiedUnix;

	public string Owner = "";

	public string Note = "";

	public string DisplayName => "Grave of " + (string.IsNullOrEmpty(Owner) ? "someone" : Owner);

	public string DiedText
	{
		get
		{
			if (DiedUnix <= 0)
			{
				return "";
			}
			return DateTimeOffset.FromUnixTimeSeconds(DiedUnix).LocalDateTime.ToString("d MMM yyyy  HH:mm", CultureInfo.InvariantCulture);
		}
	}

	public string Encode()
	{
		return "GRAVE|" + (Listed ? "1" : "0") + "|" + DiedUnix.ToString(CultureInfo.InvariantCulture) + "|" + Clean(Owner, 40) + "|" + Clean(Note, 140);
	}

	public static bool TryDecode(string name, out GraveData d)
	{
		d = null;
		if (string.IsNullOrEmpty(name) || !name.StartsWith("GRAVE|", StringComparison.Ordinal))
		{
			return false;
		}
		string[] array = name.Split(new char[1] { '|' }, 5);
		if (array.Length < 5)
		{
			return false;
		}
		d = new GraveData();
		d.Listed = array[1] != "0";
		long.TryParse(array[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out d.DiedUnix);
		d.Owner = array[3];
		d.Note = array[4];
		return true;
	}

	public static string Clean(string s, int max)
	{
		if (s == null)
		{
			return "";
		}
		s = s.Replace('|', '/').Replace('\n', ' ').Replace('\r', ' ')
			.Trim();
		if (s.Length <= max)
		{
			return s;
		}
		return s.Substring(0, max);
	}
}
