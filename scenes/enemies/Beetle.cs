using Godot;

public partial class Beetle : CharacterBody2D
{
	[Export] public float Speed = 38f;
	[Export] public float Gravity = 900f;
	[Export] public float MaxFall = 400f;
	[Export] public float Friction = 800f;
	[Export] public int MaxHealth = 3;
	[Export] public float HurtTime = 0.18f;
	// спрайт нарисован головой влево
	[Export] public bool FacesLeft = true;

	private const string Dir = "res://sprites/enemies_sprites/bug_warrior/";

	private AnimatedSprite2D _sprite;
	private CollisionShape2D _collision;

	private SpriteFrames _idleFrames;
	private SpriteFrames _runFrames;
	private SpriteFrames _damageFrames;
	private SpriteFrames _deathFrames;
	private PackedScene _bloodScene;

	private int _hp;
	private int _dir = -1;
	private float _hurtTimer;
	private float _turnTimer;
	private bool _dead;

	public override void _Ready()
	{
		_sprite = GetNode<AnimatedSprite2D>("Sprite");
		_collision = GetNode<CollisionShape2D>("Collision");

		_idleFrames = GD.Load<SpriteFrames>(Dir + "bug_warrior_idle_animation.aseprite");
		_runFrames = GD.Load<SpriteFrames>(Dir + "bug_warrior_run_animation.aseprite");
		_damageFrames = GD.Load<SpriteFrames>(Dir + "bug_warrior_damage_animation.aseprite");
		_deathFrames = GD.Load<SpriteFrames>(Dir + "bug_warrior_death_animation.aseprite");
		_bloodScene = GD.Load<PackedScene>("res://scenes/effects/Blood.tscn");

		_idleFrames?.SetAnimationLoopMode("default", SpriteFrames.LoopMode.Linear);
		_runFrames?.SetAnimationLoopMode("default", SpriteFrames.LoopMode.Linear);
		_damageFrames?.SetAnimationLoopMode("default", SpriteFrames.LoopMode.None);
		_deathFrames?.SetAnimationLoopMode("default", SpriteFrames.LoopMode.None);

		_hp = MaxHealth;
		PlayFrames(_runFrames);
	}

	public override void _PhysicsProcess(double delta)
	{
		if (_dead)
			return;

		float dt = (float)delta;
		Vector2 v = Velocity;

		if (!IsOnFloor())
			v.Y = Mathf.Min(v.Y + Gravity * dt, MaxFall);

		if (_hurtTimer > 0f)
		{
			_hurtTimer -= dt;
			v.X = Mathf.MoveToward(v.X, 0f, Friction * dt);
			if (_hurtTimer <= 0f)
				_sprite.Modulate = Colors.White;
		}
		else
		{
			// разворот у стены и на краю платформы
			if (IsOnFloor() && _turnTimer <= 0f && (IsOnWall() || !HasFloorAhead()))
				Turn();

			v.X = _dir * Speed;
		}

		_turnTimer = Mathf.Max(0f, _turnTimer - dt);

		Velocity = v;
		MoveAndSlide();

		_sprite.FlipH = FacesLeft ? _dir > 0 : _dir < 0;

		UpdateAnimation();
	}

	public void TakeDamage(int amount)
	{
		if (_dead)
			return;

		_hp -= amount;
		if (_hp <= 0)
		{
			Die();
			return;
		}

		_hurtTimer = HurtTime;
		_sprite.Modulate = new Color(1f, 0.45f, 0.45f);

		if (_damageFrames != null)
		{
			_sprite.SpriteFrames = _damageFrames;
			_sprite.Play("default");
		}
	}

	private void Die()
	{
		_dead = true;
		Velocity = Vector2.Zero;
		_sprite.Modulate = Colors.White;

		if (_deathFrames != null)
		{
			_sprite.SpriteFrames = _deathFrames;
			_sprite.Play("default");
		}

		_collision.SetDeferred(CollisionShape2D.PropertyName.Disabled, true);

		SpawnBlood();
	}

	private void SpawnBlood()
	{
		var parent = GetParent();
		if (_bloodScene == null || parent == null)
			return;

		for (int i = 0; i < 12; i++)
		{
			var blood = _bloodScene.Instantiate<Blood>();
			parent.AddChild(blood);

			blood.GlobalPosition = GlobalPosition + new Vector2(
				GD.Randf() * 10f - 5f,
				-8f + GD.Randf() * 4f);

			blood.Velocity = new Vector2(
				GD.Randf() * 140f - 70f,
				-GD.Randf() * 130f - 30f);
		}
	}

	private void UpdateAnimation()
	{
		PlayFrames(_hurtTimer > 0f ? _damageFrames : _runFrames);
	}

	private void PlayFrames(SpriteFrames frames)
	{
		if (frames == null || _sprite == null || _sprite.SpriteFrames == frames)
			return;

		_sprite.SpriteFrames = frames;
		_sprite.Play("default");
	}

	private void Turn()
	{
		_dir = -_dir;
		_turnTimer = 0.25f;
	}

	private bool HasFloorAhead()
	{
		Vector2 from = GlobalPosition + new Vector2(_dir * 9f, 4f);

		var query = PhysicsRayQueryParameters2D.Create(from, from + new Vector2(0f, 12f), 1);
		query.Exclude = new Godot.Collections.Array<Rid> { GetRid() };

		return GetWorld2D().DirectSpaceState.IntersectRay(query).Count > 0;
	}
}
