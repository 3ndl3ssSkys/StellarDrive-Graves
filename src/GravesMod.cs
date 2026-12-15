using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using FishNet.Connection;
using FishNet.Serializing;
using Graves.Common;
using HarmonyLib;
using Items.Interface.Service;
using Items.Model;
using Managers.Interface.Model;
using Managers.Interface.Services;
using MelonLoader;
using Players;
using Players.Interface.Services;
using Players.Services;
using Ships;
using Ships.Interface.Model;
using Ships.Interface.Model.Parts;
using Ships.Interface.Model.Parts.State;
using Ships.Interface.Model.State;
using Ships.Interface.Services;
using Ships.Services;
using TMPro;
using UI.Inventory;
using UnityEngine;
using UnityEngine.Localization.Components;

namespace Graves;

public class GravesMod : MelonMod
{
	private class ClientGrave
	{
		public GraveData Data;

		public List<StatefulPart> Plots = new List<StatefulPart>();
	}

	public static GravesMod I;

	private MelonPreferences_Category _cat;

	private MelonPreferences_Entry<bool> _whenEmpty;

	private MelonPreferences_Entry<float> _reach;

	private ModChannel<GraveMsg> _net;

	private ModMenu _menu;

	public static string LastReply;

	private PartContext _ctx;

	private string _status = "";

	private bool _editingNote;

	private string _noteDraft = "";

	public static bool MenuOpen
	{
		get
		{
			if (I != null)
			{
				return I._menu.IsOpen;
			}
			return false;
		}
	}

	public override void OnInitializeMelon()
	{
		I = this;
		Log.Logger = base.LoggerInstance;
		_cat = MelonPreferences.CreateCategory("Graves");
		_whenEmpty = _cat.CreateEntry("GraveWhenEmpty", default_value: false, null, "Leave a grave even when the player died carrying nothing.");
		_reach = _cat.CreateEntry("VisitReach", 6f, null, "How close (metres) a player must be to a grave to use its menu. Checked by the host.");
		GraveServer.GraveWhenEmpty = _whenEmpty.Value;
		GraveServer.VisitReach = _reach.Value;
		GraveParts.Register();
		HarmonyLib.Harmony harmony = base.HarmonyInstance;
		PartKit.Patch(harmony);
		GraveServer.Patch(harmony);
		harmony.Patch(AccessTools.Method(typeof(ShipTargetProvisionService), "GetTargetsInWorld"), null, new HarmonyMethod(typeof(GravesMod), "TargetsPostfix"));
		harmony.Patch(AccessTools.Method(typeof(ShipTargetProvisionService), "GetTargetName"), null, new HarmonyMethod(typeof(GravesMod), "TargetNamePostfix"));
		harmony.Patch(AccessTools.Method(typeof(StorageMenuActivator), "ShowMenu"), null, new HarmonyMethod(typeof(GravesMod), "StorageMenuPostfix"));
		_net = new ModChannel<GraveMsg>(Write, Read);
		_net.OnServer = OnServerMsg;
		_net.OnClient = OnClientMsg;
		_menu = new ModMenu("GRAVE", 293502)
		{
			Width = 480f,
			Height = 400f,
			Draw = DrawMenu,
			OnClosed = delegate
			{
				_editingNote = false;
			}
		};
		base.LoggerInstance.Msg("ready - a player's belongings are buried where they die. Recycle a grave (or use its menu) to take them back.");
	}

	private static void Write(Writer w, GraveMsg m)
	{
		w.WriteUInt8Unpacked(m.Kind);
		w.WriteUInt32(m.Ship);
		w.WriteUInt16(m.Part);
		w.WriteString(m.Text ?? "");
		w.WriteBoolean(m.Flag);
	}

	private static GraveMsg Read(Reader r)
	{
		return new GraveMsg
		{
			Kind = r.ReadUInt8Unpacked(),
			Ship = r.ReadUInt32(),
			Part = r.ReadUInt16(),
			Text = r.ReadStringAllocated(),
			Flag = r.ReadBoolean()
		};
	}

	public override void OnUpdate()
	{
		try
		{
			_net.Update();
		}
		catch (Exception ex)
		{
			Log.Once("net", "graves network: " + ex.Message);
		}
		try
		{
			PartKit.Tick();
		}
		catch (Exception ex2)
		{
			Log.Once("partkit-tick", "research/menu placement: " + ex2.Message);
		}
		try
		{
			_menu.Update();
		}
		catch (Exception ex3)
		{
			Log.Once("menu", "graves menu: " + ex3.Message);
		}
		if (_menu.IsOpen && !GraveStillThere())
		{
			_menu.Close();
		}
	}

	public override void OnGUI()
	{
		_menu.OnGUI();
	}

	public override void OnSceneWasLoaded(int buildIndex, string sceneName)
	{
		Svc.Clear();
	}

	private static void TargetsPostfix(IReadOnlyCollection<Target> __result)
	{
		if (!(__result is List<Target> list))
		{
			return;
		}
		IShipsClientProvider ships = Svc.Get<IShipsClientProvider>();
		if (ships == null)
		{
			return;
		}
		list.RemoveAll(delegate(Target t)
		{
			if (t.TargetType != TargetType.Beacon)
			{
				return false;
			}
			BeaconState partState;
			GraveData d;
			return ships.TryGetPartState<BeaconState>(t.Beacon, out partState) && GraveData.TryDecode(partState.Name, out d) && !d.Listed;
		});
	}

	private static void TargetNamePostfix(ref string __result)
	{
		if (GraveData.TryDecode(__result, out var d))
		{
			__result = d.DisplayName;
		}
	}

	private static void StorageMenuPostfix(StorageMenuActivator __instance)
	{
		try
		{
			GameObject gameObject = Refl.Get(__instance, "_currentMenu") as GameObject;
			if (gameObject == null)
			{
				return;
			}
			IPlayersProviderClient playersProviderClient = Svc.Get<IPlayersProviderClient>();
			if (playersProviderClient == null || !playersProviderClient.TryGetLocalPlayerState(out var state))
			{
				return;
			}
			IShipsClientProvider shipsClientProvider = Svc.Get<IShipsClientProvider>();
			if (shipsClientProvider == null || !shipsClientProvider.TryGetShip(state.EntityId, out IShipStateRead ship) || !(ship is TrackedShip trackedShip) || !trackedShip.TryGetStatefulPart(state.PartId, out var part) || part.Settings.id != 9101)
			{
				return;
			}
			string text = "someone";
			foreach (StatefulPart statefulPart in trackedShip.StatefulParts)
			{
				if (statefulPart.Settings.id == 9100 && !(PlotDistance(statefulPart, part) > 0.35f) && GraveData.TryDecode((statefulPart.State as BeaconState)?.Name, out var d))
				{
					text = d.Owner;
				}
			}
			TMP_Text[] componentsInChildren = gameObject.GetComponentsInChildren<TMP_Text>(includeInactive: true);
			foreach (TMP_Text tMP_Text in componentsInChildren)
			{
				if (tMP_Text.text != null && tMP_Text.text.Contains("Storage"))
				{
					LocalizeStringEvent component = tMP_Text.GetComponent<LocalizeStringEvent>();
					if (component != null)
					{
						component.enabled = false;
					}
					tMP_Text.text = "Grave of " + text + "  <size=70%>(take only)</size>";
					tMP_Text.richText = true;
				}
			}
		}
		catch (Exception ex)
		{
			Log.Once("chest-title", "grave chest title: " + ex.Message);
		}
	}

	public static float PlotDistance(StatefulPart head, StatefulPart plot)
	{
		float num = float.MaxValue;
		for (int i = 1; i <= 3; i++)
		{
			for (int j = 0; j < i; j++)
			{
				Vector3 vector = GraveParts.PlotOffset + ((i == 1) ? Vector3.zero : new Vector3(((float)j - (float)(i - 1) * 0.5f) * 0.86f, 0f, 0f));
				num = Mathf.Min(num, (plot.LocalPosition - (head.LocalPosition + head.LocalRotation * vector)).magnitude);
			}
		}
		return num;
	}

	private void OnServerMsg(NetworkConnection conn, GraveMsg m)
	{
		if (m.Kind == 10)
		{
			return;
		}
		TrackedPlayerServer trackedPlayerServer = Svc.Get<PlayersServerTracker>()?.GetTrackedPlayerFromConnectionId(conn.ClientId);
		if (trackedPlayerServer != null)
		{
			string text;
			try
			{
				text = GraveServer.Handle(trackedPlayerServer, m);
			}
			catch (Exception ex)
			{
				text = "The grave could not do that.";
				Log.Error("grave request: " + ex);
			}
			_net.ToClient(conn, new GraveMsg
			{
				Kind = 10,
				Ship = m.Ship,
				Part = m.Part,
				Text = text
			});
		}
	}

	private void OnClientMsg(GraveMsg m)
	{
		if (m.Kind == 10)
		{
			_status = m.Text;
			LastReply = m.Text;
		}
	}

	public static bool SendRequest(PartContext ctx, byte kind, string text, bool flag)
	{
		LastReply = null;
		return I._net.ToServer(new GraveMsg
		{
			Kind = kind,
			Ship = ctx.ShipId,
			Part = ctx.PartId,
			Text = text,
			Flag = flag
		});
	}

	public static void CloseMenu()
	{
		if (I != null)
		{
			I._menu.Close();
		}
	}

	private void Send(byte kind, string text = "", bool flag = false)
	{
		if (!_net.ToServer(new GraveMsg
		{
			Kind = kind,
			Ship = _ctx.ShipId,
			Part = _ctx.PartId,
			Text = text,
			Flag = flag
		}))
		{
			_status = "Not connected.";
		}
		else
		{
			_status = "...";
		}
	}

	public static void OpenMenu(PartContext ctx)
	{
		if (I != null)
		{
			I._ctx = ctx;
			I._status = "";
			I._editingNote = false;
			I._menu.Open();
		}
	}

	private bool GraveStillThere()
	{
		BeaconState partState;
		return Svc.Get<IShipsClientProvider>()?.TryGetPartState<BeaconState>(_ctx, out partState) ?? false;
	}

	private ClientGrave ReadGrave()
	{
		IShipsClientProvider shipsClientProvider = Svc.Get<IShipsClientProvider>();
		if (shipsClientProvider == null || !shipsClientProvider.TryGetShip(_ctx.ShipId, out IShipStateRead ship))
		{
			return null;
		}
		if (!(ship is TrackedShip trackedShip))
		{
			return null;
		}
		if (!trackedShip.TryGetStatefulPart(_ctx.PartId, out var part))
		{
			return null;
		}
		ClientGrave clientGrave = new ClientGrave();
		GraveData.TryDecode((part.State as BeaconState)?.Name, out clientGrave.Data);
		if (clientGrave.Data == null)
		{
			clientGrave.Data = new GraveData();
		}
		foreach (StatefulPart statefulPart in trackedShip.StatefulParts)
		{
			if (statefulPart.Settings.id == 9101 && PlotDistance(part, statefulPart) < 0.35f)
			{
				clientGrave.Plots.Add(statefulPart);
			}
		}
		return clientGrave;
	}

	private void DrawMenu(ModMenu m)
	{
		ClientGrave clientGrave = ReadGrave();
		if (clientGrave == null)
		{
			GUILayout.Label("This grave is gone.");
			return;
		}
		GUILayout.Label("<b>" + clientGrave.Data.DisplayName + "</b>", new GUIStyle(GUI.skin.label)
		{
			richText = true,
			fontSize = 18
		});
		if (clientGrave.Data.DiedText.Length > 0)
		{
			GUILayout.Label("Died " + clientGrave.Data.DiedText, ModMenu.Note);
		}
		GUILayout.Space(6f);
		if (_editingNote)
		{
			GUILayout.Label("Note (shown on the headstone):");
			_noteDraft = m.TextField("gravenote", _noteDraft, 140);
			GUILayout.BeginHorizontal();
			if (GUILayout.Button("Save note"))
			{
				Send(2, _noteDraft);
				_editingNote = false;
				m.TextFocused = false;
				GUIUtility.keyboardControl = 0;
			}
			if (GUILayout.Button("Cancel"))
			{
				_editingNote = false;
				m.TextFocused = false;
				GUIUtility.keyboardControl = 0;
			}
			GUILayout.EndHorizontal();
		}
		else
		{
			GUILayout.BeginHorizontal();
			GUILayout.Label(string.IsNullOrEmpty(clientGrave.Data.Note) ? "No note." : ("Note: “" + clientGrave.Data.Note + "”"));
			if (GUILayout.Button(string.IsNullOrEmpty(clientGrave.Data.Note) ? "Set a note" : "Edit note", GUILayout.Width(110f)))
			{
				_editingNote = true;
				_noteDraft = clientGrave.Data.Note ?? "";
			}
			GUILayout.EndHorizontal();
		}
		GUILayout.Space(6f);
		IItemSettingsProvider itemSettingsProvider = Svc.Get<IItemSettingsProvider>();
		Dictionary<string, int> dictionary = new Dictionary<string, int>();
		int num = 0;
		foreach (StatefulPart plot in clientGrave.Plots)
		{
			StorageState storageState = plot.State as StorageState;
			if (storageState == null)
			{
				continue;
			}
			for (byte b = 0; b < storageState.SlotCount; b++)
			{
				InventorySlot slot = storageState.GetSlot(b);
				if (slot.HasItem && slot.Quantity != 0)
				{
					num++;
					string key = "item " + slot.ItemId;
					try
					{
						key = itemSettingsProvider.GetItemSettingsById(slot.ItemId).itemName;
					}
					catch
					{
					}
					dictionary.TryGetValue(key, out var value);
					dictionary[key] = value + slot.Quantity;
				}
			}
		}
		GUILayout.Label((num == 0) ? "The grave is empty." : ("Buried here: " + string.Join(", ", dictionary.Select((KeyValuePair<string, int> kv) => kv.Key + " x" + kv.Value).ToArray())));
		GUILayout.Space(6f);
		GUILayout.BeginHorizontal();
		GUI.enabled = num > 0;
		if (GUILayout.Button("Take everything"))
		{
			Send(1);
		}
		GUI.enabled = true;
		for (int num2 = 0; num2 < clientGrave.Plots.Count; num2++)
		{
			if (GUILayout.Button((clientGrave.Plots.Count == 1) ? "Open grave" : ("Open plot " + (num2 + 1))))
			{
				PartContext partContext = new PartContext
				{
					ShipId = _ctx.ShipId,
					PartId = clientGrave.Plots[num2].Id
				};
				m.Close();
				Svc.Get<IShipInteractionNetworkService>()?.StartInteractWithPart(new PartInteractNetworkRequest
				{
					ShipId = partContext.ShipId,
					PartId = partContext.PartId
				});
				return;
			}
		}
		GUILayout.EndHorizontal();
		if (GUILayout.Button(clientGrave.Data.Listed ? "Remove from targeting computers" : "Show on targeting computers again"))
		{
			Send(3, "", !clientGrave.Data.Listed);
		}
		GUILayout.Label(clientGrave.Data.Listed ? "Listed on targeting computers - you can navigate back here." : "Not listed on targeting computers.", ModMenu.Note);
		GUILayout.FlexibleSpace();
		GUILayout.Label("Recycle the headstone or plot to dissolve the grave: everything in it goes to your inventory.", ModMenu.Note);
		if (!string.IsNullOrEmpty(_status))
		{
			GUILayout.Label(_status);
		}
	}
}
