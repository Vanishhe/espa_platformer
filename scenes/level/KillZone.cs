using Godot;

// Зона смерти. Ставится на дно ям, под уровнем или за его краями.
// Когда игрок попадает внутрь — он мгновенно умирает (срабатывает обычная
// смерть с анимацией и перезапуском текущего уровня).
public partial class KillZone : Area2D
{
	public override void _Ready()
	{
		BodyEntered += OnBodyEntered;
	}

	private void OnBodyEntered(Node2D body)
	{
		if (body is Player player && !player.IsDead)
			player.Kill();
	}
}
