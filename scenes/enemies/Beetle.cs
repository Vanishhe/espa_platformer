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

	[ExportGroup("Атака")]
	// с какого расстояния замечает игрока
	[Export] public float AggroRange = 130f;
	// на какой высоте ещё замечает (по вертикали)
	[Export] public float AggroHeight = 48f;
	// сила прыжка в начале замаха
	[Export] public float JumpForce = 300f;
	// длительность замаха (готовит рывок)
	[Export] public float WindupTime = 0.45f;
	// скорость рывка
	[Export] public float ChargeSpeed = 210f;
	// длительность рывка
	[Export] public float ChargeTime = 0.38f;
	// восстановление после рывка
	[Export] public float RecoverTime = 0.55f;
	// пауза между атаками
	[Export] public float AggroCooldown = 1.1f;

	private const string Dir = "res://sprites/enemies_sprites/bug_warrior/";

	private enum State { Patrol, Windup, Charge, Recover }

	private AnimatedSprite2D _sprite;
	private CollisionShape2D _collision;

	private SpriteFrames _idleFrames;
	private SpriteFrames _runFrames;
	private SpriteFrames _damageFrames;
	private SpriteFrames _deathFrames;
	private SpriteFrames _windupFrames;
	private SpriteFrames _chargeFrames;
	private PackedScene _bloodScene;

	private int _hp;
	private int _dir = -1;
	private float _hurtTimer;
	private float _turnTimer;
	private float _stateTimer;
	private float _aggroTimer;
	private State _state = State.Patrol;
	private Node2D _player;
	private bool _dead;

	public override void _Ready()
	{
		_sprite = GetNode<AnimatedSprite2D>("Sprite");
		_collision = GetNode<CollisionShape2D>("Collision");

		_idleFrames = GD.Load<SpriteFrames>(Dir + "bug_warrior_idle_animation.aseprite");
		_runFrames = GD.Load<SpriteFrames>(Dir + "bug_warrior_run_animation.aseprite");
		_damageFrames = GD.Load<SpriteFrames>(Dir + "bug_warrior_damage_animation.aseprite");
		_deathFrames = GD.Load<SpriteFrames>(Dir + "bug_warrior_death_animation.aseprite");
		_windupFrames = GD.Load<SpriteFrames>(Dir + "bug_warrior_windup_animation.aseprite");
		_chargeFrames = GD.Load<SpriteFrames>(Dir + "bug_warrior_charge_animation.aseprite");
		_bloodScene = GD.Load<PackedScene>("res://scenes/effects/Blood.tscn");

		_idleFrames?.SetAnimationLoopMode("default", SpriteFrames.LoopMode.Linear);
		_runFrames?.SetAnimationLoopMode("default", SpriteFrames.LoopMode.Linear);
		_damageFrames?.SetAnimationLoopMode("default", SpriteFrames.LoopMode.None);
		_deathFrames?.SetAnimationLoopMode("default", SpriteFrames.LoopMode.None);
		_windupFrames?.SetAnimationLoopMode("default", SpriteFrames.LoopMode.None);
		_chargeFrames?.SetAnimationLoopMode("default", SpriteFrames.LoopMode.Linear);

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

		_aggroTimer = Mathf.Max(0f, _aggroTimer - dt);
		_turnTimer = Mathf.Max(0f, _turnTimer - dt);

		if (_hurtTimer > 0f)
		{
			_hurtTimer -= dt;
			v.X = Mathf.MoveToward(v.X, 0f, Friction * dt);
			if (_hurtTimer <= 0f)
				_sprite.Modulate = Colors.White;
		}
		else
		{
			switch (_state)
			{
				case State.Patrol:
					TickPatrol(dt, ref v);
					break;
				case State.Windup:
					TickWindup(dt, ref v);
					break;
				case State.Charge:
					TickCharge(dt, ref v);
					break;
				case State.Recover:
					TickRecover(dt, ref v);
					break;
			}
		}

		Velocity = v;
		MoveAndSlide();

		CheckContactDamage();

		_sprite.FlipH = FacesLeft ? _dir > 0 : _dir < 0;

		UpdateAnimation();
	}

	private void TickPatrol(float dt, ref Vector2 v)
	{
		// разворот у стены и на краю платформы
		if (IsOnFloor() && _turnTimer <= 0f && (IsOnWall() || !HasFloorAhead()))
			Turn();

		v.X = _dir * Speed;

		if (_aggroTimer <= 0f && IsOnFloor() && PlayerInRange())
			StartWindup(ref v);
	}

	private void TickWindup(float dt, ref Vector2 v)
	{
		// в замахе торчим на месте (горизонтально), ждём приземления
		v.X = Mathf.MoveToward(v.X, 0f, Friction * dt);

		_stateTimer -= dt;
		if (_stateTimer <= 0f && IsOnFloor())
			StartCharge(ref v);
	}

	private void TickCharge(float dt, ref Vector2 v)
	{
		v.X = _dir * ChargeSpeed;

		_stateTimer -= dt;

		bool hitWall = IsOnWall();
		bool edge = IsOnFloor() && !HasFloorAhead();

		if (_stateTimer <= 0f || hitWall || edge)
			StartRecover();
	}

	private void TickRecover(float dt, ref Vector2 v)
	{
		v.X = Mathf.MoveToward(v.X, 0f, Friction * dt);

		_stateTimer -= dt;
		if (_stateTimer <= 0f)
		{
			_state = State.Patrol;
			_aggroTimer = AggroCooldown;
		}
	}

	private void StartWindup(ref Vector2 v)
	{
		_state = State.Windup;
		_stateTimer = WindupTime;

		var player = GetPlayer();
		if (player != null)
			_dir = player.GlobalPosition.X < GlobalPosition.X ? -1 : 1;

		// подпрыгивает и замахивается
		v.X *= 0.25f;
		v.Y = -JumpForce;

		PlayFrames(_windupFrames);
	}

	private void StartCharge(ref Vector2 v)
	{
		_state = State.Charge;
		_stateTimer = ChargeTime;

		var player = GetPlayer();
		if (player != null)
			_dir = player.GlobalPosition.X < GlobalPosition.X ? -1 : 1;

		v.X = _dir * ChargeSpeed;

		PlayFrames(_chargeFrames);
	}

	private void StartRecover()
	{
		_state = State.Recover;
		_stateTimer = RecoverTime;
		PlayFrames(_idleFrames);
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
		if (_hurtTimer > 0f)
			return;

		PlayFrames(_state switch
		{
			State.Windup => _windupFrames,
			State.Charge => _chargeFrames,
			State.Recover => _idleFrames,
			_ => _runFrames,
		});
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

	private void CheckContactDamage()
	{
		if (GetPlayer() is not Player player)
			return;

		Vector2 d = player.GlobalPosition - GlobalPosition;
		if (Mathf.Abs(d.X) <= 20f && Mathf.Abs(d.Y) <= 20f)
			player.TakeDamage(1, GlobalPosition);
	}

	private Node2D GetPlayer()
	{
		if (_player == null || !IsInstanceValid(_player))
			_player = GetTree().GetFirstNodeInGroup("player") as Node2D;

		return _player;
	}

	private bool PlayerInRange()
	{
		var player = GetPlayer();
		if (player == null)
			return false;

		Vector2 d = player.GlobalPosition - GlobalPosition;
		return Mathf.Abs(d.X) <= AggroRange && Mathf.Abs(d.Y) <= AggroHeight;
	}

	private bool HasFloorAhead()
	{
		Vector2 from = GlobalPosition + new Vector2(_dir * 9f, 4f);

		var query = PhysicsRayQueryParameters2D.Create(from, from + new Vector2(0f, 12f), 1);
		query.Exclude = new Godot.Collections.Array<Rid> { GetRid() };

		return GetWorld2D().DirectSpaceState.IntersectRay(query).Count > 0;
	}
}
