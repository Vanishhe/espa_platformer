using Godot;

public partial class Pickup : Area2D
{
	public enum Kind
	{
		Health,
		Ammo,
		Info
	}

	[Export] public Kind Type = Kind.Health;
	[Export] public int Amount = 1;
	[Export] public float BobAmplitude = 1.5f;
	[Export] public float BobSpeed = 2.5f;

	// Текст, который показывается при подборе информационного предмета.
	[Export] public string Title = "";
	[Export(PropertyHint.MultilineText)] public string Text = "";

	private AnimatedSprite2D _sprite;
	private float _time;
	private Vector2 _spriteHome;

	public override void _Ready()
	{
		_sprite = GetNode<AnimatedSprite2D>("Sprite");
		_spriteHome = _sprite.Position;

		string path = Type switch
		{
			Kind.Ammo => "res://sprites/props/pickups/ammo_sprite.png",
			Kind.Info => "res://sprites/props/pickups/info_sprite.png",
			_ => "res://sprites/props/pickups/heal_sprite.png",
		};

		_sprite.SpriteFrames = SpriteSheetUtil.BuildStrip(path, 23, 23, 12f);
		_sprite.Play("default");

		BodyEntered += OnBodyEntered;
	}

	public override void _Process(double delta)
	{
		if (_sprite == null)
			return;

		_time += (float)delta;
		// качаем только вверх: низ спрайта не должен уходить в пол
		float bob = (Mathf.Sin(_time * BobSpeed) * 0.5f + 0.5f) * BobAmplitude;
		_sprite.Position = _spriteHome + new Vector2(0f, -bob);
	}

	private void OnBodyEntered(Node2D body)
	{
		if (body is not Player player)
			return;

		if (Type == Kind.Health)
		{
			player.Heal(Amount);
		}
		else if (Type == Kind.Ammo)
		{
			player.AddAmmo(Amount);
		}
		else if (Type == Kind.Info)
		{
			player.ShowLore(Title, Text);
		}

		QueueFree();
	}
}
