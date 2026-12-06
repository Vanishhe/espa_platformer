using Godot;

// Ворота на следующую локу. Это обычный пропс: поставь его куда угодно,
// и игрок, зайдя в него, перейдёт на сцену из TargetScenePath.
// Если TargetScenePath пуст, берётся NextScenePath у корневого узла уровня.
public partial class Gate : Area2D
{
	[Export] public string TargetScenePath = "";

	private bool _armed;
	private bool _leaving;

	public override void _Ready()
	{
		BodyEntered += OnBodyEntered;
		BodyExited += OnBodyExited;

		// Если игрок заспавнился прямо в воротах, не телепортируем его сразу:
		// ворота "взведутся", когда он из них выйдет.
		Callable.From(ArmIfClear).CallDeferred();
	}

	private void ArmIfClear()
	{
		_armed = !HasPlayerInside();
	}

	private bool HasPlayerInside()
	{
		foreach (var body in GetOverlappingBodies())
		{
			if (body is Player)
				return true;
		}
		return false;
	}

	private void OnBodyExited(Node2D body)
	{
		if (body is Player)
			_armed = true;
	}

	private void OnBodyEntered(Node2D body)
	{
		if (!_armed || _leaving)
			return;

		if (body is not Player player || player.IsDead)
			return;

		string path = TargetScenePath;
		if (string.IsNullOrEmpty(path))
			path = FindLevel()?.NextScenePath ?? "";

		if (string.IsNullOrEmpty(path))
		{
			GD.PushWarning("Gate: не задан TargetScenePath, а у уровня пустой NextScenePath");
			return;
		}

		_leaving = true;
		// Нельзя менять сцену прямо из физического колбэка — откладываем на кадр.
		GetTree().CallDeferred(SceneTree.MethodName.ChangeSceneToFile, path);
	}

	private Level FindLevel()
	{
		Node node = this;
		while (node != null)
		{
			if (node is Level level)
				return level;
			node = node.GetParent();
		}
		return null;
	}
}
