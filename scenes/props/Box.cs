using Godot;

// Коробка — не физическое препятствие, а цель для сварки.
// Area2D на слое 1: игрок проходит сквозь неё, а луч лазера её задевает.
public partial class Box : Area2D
{
	private const string DamagedPath = "res://sprites/props/environment/damaged_box_sprite.png";

	private Sprite2D _sprite;

	public bool IsBroken { get; private set; }

	public override void _Ready()
	{
		_sprite = GetNodeOrNull<Sprite2D>("Sprite");
	}

	// Луч попал в коробку — меняем спрайт на сломанный.
	public void Break()
	{
		if (IsBroken)
			return;

		IsBroken = true;

		var damaged = GD.Load<Texture2D>(DamagedPath);
		if (damaged != null && _sprite != null)
			_sprite.Texture = damaged;
	}
}
