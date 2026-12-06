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
	// труп, который остаётся после смерти
	[Export] public Texture2D CorpseTexture;
	// насколько опустить труп относительно коллизии, чтобы лапы стояли на полу
	// (у арта лапы чуть ниже низа коллизии)
	[Export] public float CorpseDrop = 3f;

	[ExportGroup("Атака")]
	// с какого расстояния замечает игрока (стены не мешают зрению)
	[Export] public float AggroRange = 160f;
	// на какой высоте ещё замечает (по вертикали)
	[Export] public float AggroHeight = 56f;
	// сила прыжка (замах и прыжок через препятствия)
	[Export] public float JumpForce = 300f;
	// с какого расстояния начинает готовить рывок
	[Export] public float AttackRange = 72f;
	// на какой высоте ещё атакует
	[Export] public float AttackHeight = 36f;
	// длительность замаха (готовит рывок)
	[Export] public float WindupTime = 0.45f;
	// скорость сближения
	[Export] public float ChaseSpeed = 48f;
	// скорость рывка
	[Export] public float ChargeSpeed = 210f;
	// длительность рывка
	[Export] public float ChargeTime = 0.38f;
	// восстановление после рывка
	[Export] public float RecoverTime = 0.55f;
	// пауза между атаками
	[Export] public float AggroCooldown = 1.1f;
	// пауза между прыжками через препятствия
	[Export] public float ObstacleJumpCooldown = 0.5f;

	private const string Dir = "res://sprites/enemies_sprites/bug_warrior/";

	private enum State { Patrol, Chase, Windup, Charge, Recover }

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
	private float _jumpTimer;
	private float _stateTimer;
	private float _aggroTimer;
	private State _state = State.Patrol;
	private Node2D _player;
	private bool _dead;
	private bool _corpsePending;

	public int CurrentHealth => _hp;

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
		float dt = (float)delta;

		if (_dead)
		{
			// Труп не должен застывать в воздухе: пока не приземлился - падаем.
			TickDeathFall(dt);
			return;
		}

		Vector2 v = Velocity;

		if (!IsOnFloor())
			v.Y = Mathf.Min(v.Y + Gravity * dt, MaxFall);

		_aggroTimer = Mathf.Max(0f, _aggroTimer - dt);
		_turnTimer = Mathf.Max(0f, _turnTimer - dt);
		_jumpTimer = Mathf.Max(0f, _jumpTimer - dt);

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
				case State.Chase:
					TickChase(dt, ref v);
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

		// стены не мешают: замечаем игрока и начинаем сближение
		if (PlayerDetected())
			StartChase();
	}

	private void TickChase(float dt, ref Vector2 v)
	{
		var player = GetPlayer();
		if (player == null)
		{
			_state = State.Patrol;
			return;
		}

		Vector2 d = player.GlobalPosition - GlobalPosition;

		// если игрок ушёл далеко — возвращаемся к патрулю
		if (!PlayerDetected() && _aggroTimer <= 0f)
		{
			_state = State.Patrol;
			return;
		}

		// держим направление на игрока
		if (Mathf.Abs(d.X) > 2f)
			_dir = d.X < 0f ? -1 : 1;

		v.X = _dir * ChaseSpeed;

		// перепрыгиваем стены и провалы на пути, а также запрыгиваем
		// к игроку, если он выше нас (например, стоит на платформе).
		bool playerAbove = d.Y < -AttackHeight * 0.5f && Mathf.Abs(d.X) <= AggroRange;
		if (ShouldJumpObstacle())
		{
			v.Y = -JumpForce;
		}
		else if (playerAbove && IsOnFloor() && _jumpTimer <= 0f)
		{
			v.Y = -JumpForce;
			_jumpTimer = ObstacleJumpCooldown;
		}

		// вблизи переходим в замах и рывок — независимо от того, стреляет ли игрок
		bool inAttackRange = Mathf.Abs(d.X) <= AttackRange && Mathf.Abs(d.Y) <= AttackHeight;
		if (inAttackRange && _aggroTimer <= 0f && IsOnFloor())
		{
			StartWindup(ref v);
		}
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
			_aggroTimer = AggroCooldown;

			// если игрок всё ещё рядом — продолжаем сближение, а не патруль
			_state = PlayerDetected() ? State.Chase : State.Patrol;
		}
	}

	private void StartChase()
	{
		_state = State.Chase;

		var player = GetPlayer();
		if (player != null)
			_dir = player.GlobalPosition.X < GlobalPosition.X ? -1 : 1;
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

		// удар поднимает жука в агрессию, даже если он был в патруле
		if (_state == State.Patrol)
			StartChase();

		if (_damageFrames != null)
		{
			_sprite.SpriteFrames = _damageFrames;
			_sprite.Play("default");
		}
	}

	private void Die()
	{
		_dead = true;
		// Гасим только горизонталь: тело должно упасть на пол, а не замереть в воздухе.
		Velocity = new Vector2(0f, Mathf.Min(Velocity.Y, 0f));
		_sprite.Modulate = Colors.White;

		if (_deathFrames != null)
		{
			_sprite.SpriteFrames = _deathFrames;
			_sprite.Play("default");
			// после анимации смерти спрайт убираем: остаётся ровно один труп
			_sprite.AnimationFinished += OnDeathAnimationFinished;
		}
		else
		{
			_corpsePending = true;
		}

		// Коллизию выключаем только после приземления, иначе тело провалится сквозь пол.
		SpawnBlood();
	}

	private void OnDeathAnimationFinished()
	{
		_sprite.AnimationFinished -= OnDeathAnimationFinished;
		// Не прячем тело сразу: ждём приземления, иначе труп появится в воздухе.
		_corpsePending = true;
	}

	private void TickDeathFall(float dt)
	{
		Vector2 v = Velocity;
		v.X = Mathf.MoveToward(v.X, 0f, Friction * dt);
		if (!IsOnFloor())
			v.Y = Mathf.Min(v.Y + Gravity * dt, MaxFall);

		Velocity = v;
		MoveAndSlide();

		if (_corpsePending && IsOnFloor())
			FinishDeath();

		// Страховка от падения в бесконечность.
		if (GlobalPosition.Y > 4000f)
			QueueFree();
	}

	private void FinishDeath()
	{
		_corpsePending = false;
		SpawnCorpse();
		_sprite.Visible = false;
		_collision.SetDeferred(CollisionShape2D.PropertyName.Disabled, true);
		// Тело больше не двигаем: труп уже лежит на полу.
		SetPhysicsProcess(false);
	}

	private void SpawnCorpse()
	{
		if (CorpseTexture == null)
			return;

		var parent = GetParent();
		if (parent == null)
			return;

		// Выравниваем по видимым пикселям текстуры, а не по её полному размеру:
		// прозрачные поля PNG иначе заставляют труп "висеть" над полом.
		Rect2I used = new(0, 0, (int)CorpseTexture.GetWidth(), (int)CorpseTexture.GetHeight());
		Image image = CorpseTexture.GetImage();
		if (image != null)
			used = image.GetUsedRect();

		const float feetY = 8f; // низ коллизии тела (Collision.position.Y + size.Y / 2)
		var corpse = new Sprite2D
		{
			Texture = CorpseTexture,
			Centered = false,
			Offset = new Vector2(-used.Position.X - used.Size.X / 2f, -used.Position.Y - used.Size.Y),
			Position = Position + new Vector2(0f, feetY + CorpseDrop),
			FlipH = _sprite.FlipH,
		};

		parent.AddChild(corpse);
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

	private bool PlayerDetected()
	{
		var player = GetPlayer();
		if (player == null)
			return false;

		// расстояние считается без учёта стен: жук замечает игрока за препятствиями
		Vector2 d = player.GlobalPosition - GlobalPosition;
		return Mathf.Abs(d.X) <= AggroRange && Mathf.Abs(d.Y) <= AggroHeight;
	}

	private bool PlayerShooting()
	{
		return GetPlayer() is Player player && player.IsShooting;
	}

	// прыжок через стену или провал, если впереди путь перекрыт
	private bool ShouldJumpObstacle()
	{
		if (!IsOnFloor() || _jumpTimer > 0f)
			return false;

		bool blocked = IsOnWall() || WallAhead();
		bool gap = !HasFloorAhead();

		if (!blocked && !gap)
			return false;

		// если это провал, а игрок не с другой стороны — не сигаем в пустоту
		if (gap && !blocked)
		{
			var player = GetPlayer();
			if (player == null)
				return false;

			float toward = (player.GlobalPosition.X - GlobalPosition.X) * _dir;
			if (toward <= 8f)
				return false;
		}

		_jumpTimer = ObstacleJumpCooldown;
		return true;
	}

	private bool WallAhead()
	{
		Vector2 from = GlobalPosition + new Vector2(0f, -2f);
		Vector2 to = from + new Vector2(_dir * 14f, 0f);

		var query = PhysicsRayQueryParameters2D.Create(from, to, 1);
		query.Exclude = new Godot.Collections.Array<Rid> { GetRid() };

		return GetWorld2D().DirectSpaceState.IntersectRay(query).Count > 0;
	}

	private bool HasFloorAhead()
	{
		Vector2 from = GlobalPosition + new Vector2(_dir * 9f, 4f);

		var query = PhysicsRayQueryParameters2D.Create(from, from + new Vector2(0f, 12f), 1);
		query.Exclude = new Godot.Collections.Array<Rid> { GetRid() };

		return GetWorld2D().DirectSpaceState.IntersectRay(query).Count > 0;
	}
}
