using Ships.Interface.Model.Parts;
using Ships.Interface.Model.Parts.State;
using Ships.Interface.Model.Parts.StateTypes;
using Ships.Parts.Common;
using TMPro;

namespace Graves;

public class GraveStoneVisual : DefaultShipPartVisuals
{
	private TextMeshPro _text;

	public override void SetNetworkState(IStatefulPartState state)
	{
		Apply(state);
	}

	public override void ReactToNetworkStateChange(StatefulPartStateChangeEvent change)
	{
		Apply(change.NewState);
	}

	private void Apply(IStatefulPartState state)
	{
		BeaconState beaconState = state as BeaconState;
		if (beaconState == null)
		{
			return;
		}
		if (_text == null)
		{
			_text = GetComponentInChildren<TextMeshPro>(includeInactive: true);
		}
		if (_text == null)
		{
			return;
		}
		if (!GraveData.TryDecode(beaconState.Name, out var d))
		{
			_text.text = "HERE LIES\n<b>?</b>";
			return;
		}
		string text = "<size=60%>HERE LIES</size>\n<b>" + Esc(d.Owner) + "</b>";
		if (d.DiedText.Length > 0)
		{
			text = text + "\n<size=45%>" + d.DiedText + "</size>";
		}
		if (!string.IsNullOrEmpty(d.Note))
		{
			text = text + "\n<size=48%><i>" + Esc(d.Note) + "</i></size>";
		}
		_text.text = text;
	}

	private static string Esc(string s)
	{
		return (s ?? "").Replace("<", "‹").Replace(">", "›");
	}
}
