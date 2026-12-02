using Godot;

public partial class Level : Node2D
{
	// куда переходить, когда игрок встал в ворота
	[Export] public string NextScenePath = "";

	// 4 тайла ворот в тайлсете: 2×2
	private static readonly Vector2I[] DoorTiles =
	{
		new(0, 1), new(1, 1),
		new(0, 2), new(1, 2),
	};

	private bool _leaving;
	private bool _armed;

	public override void _PhysicsProcess(double delta)
	{
		if (_leaving || string.IsNullOrEmpty(NextScenePath))
			return;

		var player = GetTree().GetFirstNodeInGroup("player") as Node2D;
		if (player == null)
			return;

		if (player is Player p && p.IsDead)
			return;

		var terrain = GetNodeOrNull<TileMapLayer>("Terrain");
		if (terrain == null)
			return;

		Vector2I cell = terrain.LocalToMap(terrain.ToLocal(player.GlobalPosition));
		Vector2I atlas = terrain.GetCellAtlasCoords(cell);

		bool onDoor = false;
		foreach (var door in DoorTiles)
		{
			if (atlas == door)
			{
				onDoor = true;
				break;
			}
		}

		// если сцена стартует прямо в воротах — ждём, пока игрок из них выйдет
		if (!onDoor)
		{
			_armed = true;
			return;
		}

		if (!_armed)
			return;

		_leaving = true;
		GetTree().ChangeSceneToFile(NextScenePath);
	}
}
