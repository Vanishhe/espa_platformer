using Godot;

public partial class Blood : Sprite2D
{
	[Export] public Texture2D ParticleTexture;

	public Vector2 Velocity;
	public float Gravity = 700f;
	public float Life = 5f;

	private bool _landed;
	private float _life;

	public override void _Ready()
	{
		if (ParticleTexture != null)
			Texture = ParticleTexture;

		_life = Life;
	}

	public override void _PhysicsProcess(double delta)
	{
		float dt = (float)delta;

		if (_landed)
		{
			_life -= dt;
			if (_life <= 0f)
			{
				QueueFree();
				return;
			}

			if (_life < 1f)
				Modulate = new Color(1f, 1f, 1f, _life);

			return;
		}

		Velocity.Y += Gravity * dt;
		Vector2 next = GlobalPosition + Velocity * dt;

		// падает вниз — проверяем пол под частицей
		if (Velocity.Y > 0f)
		{
			var query = PhysicsRayQueryParameters2D.Create(
				GlobalPosition, next + new Vector2(0f, 2f), 1);
			var hit = GetWorld2D().DirectSpaceState.IntersectRay(query);

			if (hit.Count > 0)
			{
				GlobalPosition = (Vector2)hit["position"] + new Vector2(0f, -1f);
				Velocity = Vector2.Zero;
				_landed = true;
				return;
			}
		}

		GlobalPosition = next;
	}
}
