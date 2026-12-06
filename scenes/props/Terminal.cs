using Godot;

// Терминал: рабочий экран анимируется. Лазер переводит его в сломанное
// состояние и выбивает искры.
// Терминал не должен быть физическим препятствием: это Area2D на отдельном
// слое ломаемых пропсов, чтобы по нему попадал луч, но игрок проходил сквозь.
public partial class Terminal : Area2D
{
	public enum State
	{
		Working,
		Broken
	}

	private const string WorkingPath = "res://sprites/props/environment/working_terminal.png";
	private const string BrokenPath = "res://sprites/props/environment/broken_terminal.png";
	private const string SparkTexturePath = "res://sprites/effects_sprites/spark_effect.png";

	[Export] public State Variant = State.Working;
	[Export] public float Fps = 8f;
	[Export] public int SparkCount = 12;

	private AnimatedSprite2D _sprite;
	private PackedScene _sparkScene;
	private Texture2D _sparkTexture;

	public bool IsBroken => Variant == State.Broken;

	public override void _Ready()
	{
		_sprite = GetNode<AnimatedSprite2D>("Sprite");
		_sparkScene = GD.Load<PackedScene>("res://scenes/effects/Blood.tscn");
		_sparkTexture = GD.Load<Texture2D>(SparkTexturePath);

		SetState(Variant);
	}

	private void SetState(State state)
	{
		Variant = state;

		string path = state == State.Broken ? BrokenPath : WorkingPath;
		_sprite.SpriteFrames = SpriteSheetUtil.BuildStrip(path, 16, 27, Fps);
		_sprite.Play("default");
	}

	// вызывается игроком, когда лазер попал в терминал
	public void Break()
	{
		if (IsBroken)
			return;

		SetState(State.Broken);
		SpawnSparks();
	}

	private void SpawnSparks()
	{
		var parent = GetParent();
		if (_sparkScene == null || _sparkTexture == null || parent == null)
			return;

		// искры летят из района экрана
		Vector2 origin = GlobalPosition + new Vector2(0f, -16f);

		for (int i = 0; i < SparkCount; i++)
		{
			var spark = _sparkScene.Instantiate<Blood>();
			spark.ParticleTexture = _sparkTexture;
			spark.Life = 0.35f + GD.Randf() * 0.25f;
			spark.Gravity = 900f;
			// текстура 1×1 — растягиваем в короткий штрих, чтобы искра читалась
			spark.Scale = new Vector2(1f, 2f);

			parent.AddChild(spark);

			spark.GlobalPosition = origin + new Vector2(
				GD.Randf() * 12f - 6f,
				GD.Randf() * 10f - 5f);

			spark.Velocity = new Vector2(
				GD.Randf() * 180f - 90f,
				-GD.Randf() * 140f - 20f);
		}
	}
}
