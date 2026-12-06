using System;
using System.Collections.Generic;
using Godot;

public partial class Player : CharacterBody2D
{
	[Export] public float Speed = 150f;
	[Export] public float Acceleration = 1500f;
	[Export] public float Friction = 2000f;
	[Export] public float JumpVelocity = 460f;
	[Export] public float Gravity = 1200f;
	[Export] public float MaxFallSpeed = 600f;
	[Export] public float CoyoteTime = 0.1f;
	[Export] public float JumpBufferTime = 0.12f;

	// сколько держим кадр приземления (в анимации land всего 1 кадр)
	[Export] public float LandHoldTime = 0.12f;
	// минимальная скорость падения, при которой включается приземление
	[Export] public float LandMinImpact = 120f;
	// ручная подстройка привязки оружия к кисти, в пикселях
	[Export] public Vector2 GripOffset = Vector2.Zero;

	// стрельба
	[Export] public float FireCooldown = 0.26f;
	[Export] public float LaserRange = 420f;
	// 1 = стены, 4 = жуки (слой 3)
	[Export] public uint LaserMask = 5;
	// насколько можно отклонить ствол от горизонта, в градусах
	[Export(PropertyHint.Range, "0,80,1,degrees")] public float MaxAimDegrees = 15f;
	// отскок при прыжке на жука
	[Export] public float StompBounce = 320f;
	// Ниже этой высоты игрок умирает, даже если на уровне нет KillZone.
	[Export] public float FallDeathY = 4000f;

	// здоровье
	[Export] public int MaxHealth = 3;
	// неуязвимость после удара, в секундах
	[Export] public float InvulnerableTime = 1f;
	// отбрасывание при ударе
	[Export] public float HurtKnockback = 240f;
	[Export] public float HurtKnockup = 220f;

	// Боекомплект: 1 баллон = TankSeconds секунд непрерывного огня
	[Export] public int MaxTanks = 4;
	[Export] public float TankSeconds = 2f;
	[Export] public int StartTanks = 4;
	// сварочник сам восстанавливает 1 баллон раз в RechargeTime секунд
	[Export] public float RechargeTime = 3f;

	// сколько пикселей крови на лице после 1-го, 2-го и 3-го удара
	[Export] public int[] BloodPixelCounts = { 1, 3, 5 };

	public event Action HealthChanged;
	public event Action AmmoChanged;

	// "Torso" ведёт анимацию, "Legs"/"Hands" синхронизируются с ним.
	private AnimatedSprite2D _torso;
	private AnimatedSprite2D _legs;
	private AnimatedSprite2D _hands;

	private Node2D _weaponPivot;
	private Node2D _recoil;
	private Marker2D _muzzle;
	private AnimatedSprite2D _arc;
	private Camera2D _camera;
	private PackedScene _laserScene;
	private Laser _laser;
	private GodotObject _laserHit;
	private readonly List<GodotObject> _laserPropHits = new();
	private float _fireTimer;

	// Слой, на котором лежат ломаемые пропсы (терминалы, коробки и т.п.).
	// Луч их задевает, но на них не останавливается.
	private const uint PropHitMask = 16;

	// Сколько секунд платформа не мешает игроку падать вниз, когда он слезает.
	private const float DropThroughTime = 0.3f;
	private float _dropTimer;
	private readonly List<CollisionShape2D> _dropShapes = new();

	private Vector2 _pivotHome;
	private bool _facingLeft;
	private bool _aimLeft;
	private bool _shooting;
	private float _aimAngle;
	private bool _wasOnFloor = true;
	private float _landTimer;
	private float _stompTimer;
	private float _coyote;
	private float _buffer;

	private int _hp;
	// Здоровье переносится между уровнями. Статика живёт, пока запущен
	// процесс игры; -1 означает «игрок ещё не начинал».
	private static int _carriedHealth = -1;
	private static int _carriedHits;
	private float _ammoTime;
	private float _rechargeTimer;
	private float _invulnTimer;
	private bool _dead;

	// звук сварочника: старт -> петля -> стоп
	private AudioStreamPlayer _welderStart;
	private AudioStreamPlayer _welderLoop;
	private AudioStreamPlayer _welderStop;
	private bool _welderSounding;
	private float _welderStartTimer;
	private AnimatedSprite2D _deathSprite;
	private SpriteFrames _deathFrames;

	// пиксели крови на лице (индикация HP)
	private readonly List<Sprite2D> _faceBlood = new();
	private readonly List<Vector2> _bloodOffsets = new();
	private readonly Dictionary<(string, int), FaceSample> _faceCache = new();
	private readonly Dictionary<(string, int), FaceSample> _deathFaceCache = new();
	private Texture2D _bloodPixel;
	private int _hitsTaken;

	private readonly struct FaceSample
	{
		public readonly Vector2 Center;
		public readonly Vector2[] Pixels;

		public FaceSample(Vector2 center, Vector2[] pixels)
		{
			Center = center;
			Pixels = pixels;
		}
	}

	// кэш вертикальной позиции кисти для каждой (анимация, кадр)
	private readonly Dictionary<(string, int), float> _gripYCache = new();
	private float _refGripY;
	private bool _refReady;
	private float _handOffsetY;

	public override void _Ready()
	{
		AddToGroup("player");

		_torso = GetNodeOrNull<AnimatedSprite2D>("Torso");
		_legs = GetNodeOrNull<AnimatedSprite2D>("Legs");
		_hands = GetNodeOrNull<AnimatedSprite2D>("Hands");

		_weaponPivot = GetNode<Node2D>("WeaponPivot");
		_recoil = GetNode<Node2D>("WeaponPivot/Recoil");
		_pivotHome = _weaponPivot.Position;
		_weaponPivot.Rotation = 0f;

		_muzzle = GetNode<Marker2D>("WeaponPivot/Recoil/Gun/Muzzle");
		_arc = GetNodeOrNull<AnimatedSprite2D>("WeaponPivot/Recoil/Gun/Arc");
		_camera = GetNodeOrNull<Camera2D>("Camera2D");
		_laserScene = GD.Load<PackedScene>("res://scenes/projectile/Laser.tscn");
		if (_arc != null)
		{
			_arc.Play("idle");
			_arc.Visible = false;
		}

		SetupWelderSound();

		var stomp = GetNodeOrNull<Area2D>("StompBox");
		if (stomp != null)
			stomp.BodyEntered += OnStomp;

		// Продолжаем с тем здоровьем, с которым закончили прошлый уровень.
		// Если здоровье нулевое (например, после смерти) — начинаем с полного.
		if (_carriedHealth <= 0)
		{
			_hp = MaxHealth;
			_hitsTaken = 0;
		}
		else
		{
			_hp = Mathf.Min(_carriedHealth, MaxHealth);
			_hitsTaken = Mathf.Max(0, _carriedHits);
		}

		_ammoTime = Mathf.Clamp(StartTanks, 0, MaxTanks) * TankSeconds;
		CreateBloodPixel();
		CreateDeathSprite();
		RestoreFaceBlood();

		ApplyFacing();
	}

	private void SetupWelderSound()
	{
		_welderStart = GetNodeOrNull<AudioStreamPlayer>("WelderStart");
		_welderLoop = GetNodeOrNull<AudioStreamPlayer>("WelderLoop");
		_welderStop = GetNodeOrNull<AudioStreamPlayer>("WelderStop");

		// WAV-петля по умолчанию без зацикливания — включаем вручную
		if (_welderLoop?.Stream is AudioStreamWav wav)
		{
			wav.LoopMode = AudioStreamWav.LoopModeEnum.Forward;
			wav.LoopBegin = 0;
			wav.LoopEnd = (int)(wav.GetLength() * wav.MixRate);
		}
	}

	private void UpdateWelderSound(bool firing, float dt)
	{
		if (firing)
		{
			if (!_welderSounding)
			{
				_welderSounding = true;
				_welderStop?.Stop();
				_welderStart?.Play();
				_welderStartTimer = (float)(_welderStart?.Stream?.GetLength() ?? 0.0);
			}

			if (_welderStartTimer > 0f)
			{
				_welderStartTimer -= dt;
				if (_welderStartTimer <= 0f)
					_welderLoop?.Play();
			}
			else if (_welderLoop != null && !_welderLoop.Playing)
			{
				_welderLoop.Play();
			}
		}
		else if (_welderSounding)
		{
			_welderSounding = false;
			_welderStart?.Stop();
			_welderLoop?.Stop();
			_welderStop?.Play();
		}
	}

	private void SilenceWelder()
	{
		_welderSounding = false;
		_welderStartTimer = 0f;
		_welderStart?.Stop();
		_welderLoop?.Stop();
		_welderStop?.Stop();
	}

	private void CreateBloodPixel()
	{
		// цвет крови взят из анимации смерти героя (#8A1C26)
		var img = Image.CreateEmpty(1, 1, false, Image.Format.Rgba8);
		img.SetPixel(0, 0, new Color(138f / 255f, 28f / 255f, 38f / 255f));
		_bloodPixel = ImageTexture.CreateFromImage(img);
	}

	private void CreateDeathSprite()
	{
		_deathFrames = GD.Load<SpriteFrames>("res://sprites/GG_sprites/hero_death_animation.aseprite");
		if (_deathFrames == null)
			return;

		_deathFrames.SetAnimationLoopMode("default", SpriteFrames.LoopMode.None);

		_deathSprite = new AnimatedSprite2D
		{
			Name = "DeathSprite",
			SpriteFrames = _deathFrames,
			Visible = false,
		};
		AddChild(_deathSprite);
	}

	// корпус/руки/пушка смотрят на прицел только во время стрельбы
	private bool UpperLeft => _shooting ? _aimLeft : _facingLeft;

	private void ApplyFacing()
	{
		bool upperLeft = UpperLeft;

		_recoil.Scale = new Vector2(upperLeft ? -1f : 1f, 1f);
		_weaponPivot.Position = new Vector2(
			upperLeft ? -_pivotHome.X : _pivotHome.X,
			_pivotHome.Y + _handOffsetY + GripOffset.Y);
		_weaponPivot.Rotation = upperLeft ? _aimAngle : -_aimAngle;
	}

	private void UpdateAim()
	{
		Vector2 toMouse = GetGlobalMousePosition() - GlobalPosition;

		if (Mathf.Abs(toMouse.X) > 2f)
			_aimLeft = toMouse.X < 0f;

		float angle = Mathf.Atan2(-toMouse.Y, Mathf.Abs(toMouse.X));
		float limit = Mathf.DegToRad(MaxAimDegrees);
		_aimAngle = Mathf.Clamp(angle, -limit, limit);
	}

	private Vector2 AimDirection()
	{
		bool upperLeft = UpperLeft;
		return (upperLeft ? Vector2.Left : Vector2.Right)
			.Rotated(upperLeft ? _aimAngle : -_aimAngle);
	}

	private void PlayAll(string anim)
	{
		if (_torso == null || _torso.SpriteFrames == null)
			return;

		if (!_torso.SpriteFrames.HasAnimation(anim))
			anim = "idle";

		_torso.Play(anim);
		_torso.FlipH = UpperLeft;

		SyncLayer(_legs, anim, _facingLeft);
		SyncLayer(_hands, anim, UpperLeft);

		_handOffsetY = CalcHandOffsetY(anim, _torso.Frame);
	}

	private void SyncLayer(AnimatedSprite2D layer, string anim, bool flip)
	{
		if (layer == null || layer.SpriteFrames == null)
			return;

		if (!layer.SpriteFrames.HasAnimation(anim))
			anim = "idle";

		layer.Play(anim);
		layer.FlipH = flip;

		int count = layer.SpriteFrames.GetFrameCount(anim);
		if (count > 0)
			layer.Frame = Mathf.Min(_torso.Frame, count - 1);
	}

	// --- привязка к кисти ---------------------------------------------------
	// Читаем кадр слоя Hands, находим самый правый столбец пикселей (кулак)
	// и берём средний Y. Разница с кадром idle — это и есть смещение оружия.

	private float CalcHandOffsetY(string anim, int frame)
	{
		if (_hands == null || _hands.SpriteFrames == null)
			return 0f;

		int count = _hands.SpriteFrames.GetFrameCount(anim);
		if (count <= 0)
			return 0f;

		frame = Mathf.Clamp(frame, 0, count - 1);

		float y = GripYOf(anim, frame);

		if (!_refReady)
		{
			_refGripY = GripYOf("idle", 0);
			_refReady = true;
		}

		float offset = y - _refGripY;
		return Mathf.Clamp(offset, -8f, 8f);
	}

	private float GripYOf(string anim, int frame)
	{
		var key = (anim, frame);
		if (_gripYCache.TryGetValue(key, out float cached))
			return cached;

		float result = 0f;
		Image img = null;
		Rect2I region = new Rect2I(0, 0, 0, 0);

		var tex = _hands.SpriteFrames.GetFrameTexture(anim, frame);
		if (tex != null)
		{
			if (tex is AtlasTexture at && at.Atlas != null)
			{
				img = at.Atlas.GetImage();
				var r = at.Region;
				region = new Rect2I(
					Mathf.RoundToInt(r.Position.X),
					Mathf.RoundToInt(r.Position.Y),
					Mathf.RoundToInt(r.Size.X),
					Mathf.RoundToInt(r.Size.Y));
			}
			else
			{
				img = tex.GetImage();
				if (img != null)
					region = new Rect2I(0, 0, img.GetWidth(), img.GetHeight());
			}
		}

		if (img != null && region.Size.X > 0 && region.Size.Y > 0)
		{
			int maxX = -1;
			for (int y = 0; y < region.Size.Y; y++)
			{
				for (int x = 0; x < region.Size.X; x++)
				{
					var c = img.GetPixel(region.Position.X + x, region.Position.Y + y);
					if (c.A > 0.5f && x > maxX)
						maxX = x;
				}
			}

			if (maxX >= 0)
			{
				float sum = 0f;
				int n = 0;
				for (int x = Mathf.Max(0, maxX - 2); x <= maxX; x++)
				{
					for (int y = 0; y < region.Size.Y; y++)
					{
						var c = img.GetPixel(region.Position.X + x, region.Position.Y + y);
						if (c.A > 0.5f)
						{
							sum += y;
							n++;
						}
					}
				}
				if (n > 0)
					result = sum / n;
			}
		}

		_gripYCache[key] = result;
		return result;
	}

	public override void _PhysicsProcess(double delta)
	{
		float dt = (float)delta;

		// Возвращаем коллизию платформы даже если игрок умер во время спуска.
		TickDropThrough(dt);

		if (_dead)
		{
			TickDeathFall(dt);
			return;
		}

		// Страховка от падения в бесконечность, если на уровне нет KillZone.
		if (GlobalPosition.Y > FallDeathY)
		{
			Kill();
			return;
		}

		Vector2 v = Velocity;

		TickInvulnerability(dt);

		_shooting = Input.IsActionPressed("shoot");
		TickRecharge(dt);
		UpdateAim();

		// прыжок: буфер ввода
		if (Input.IsActionJustPressed("jump")) _buffer = JumpBufferTime;
		_buffer -= dt;

		// coyote time
		if (IsOnFloor()) _coyote = CoyoteTime;
		else _coyote -= dt;

		if (_buffer > 0f && _coyote > 0f)
		{
			v.Y = -JumpVelocity;
			_buffer = 0f;
			_coyote = 0f;
		}

		// обрезка прыжка при отпускании
		if (Input.IsActionJustReleased("jump") && v.Y < 0f)
			v.Y *= 0.45f;

		// горизонталь
		float dir = Input.GetAxis("move_left", "move_right");
		if (dir != 0f)
		{
			v.X = Mathf.MoveToward(v.X, dir * Speed, Acceleration * dt);
			_facingLeft = dir < 0f;
		}
		else
		{
			v.X = Mathf.MoveToward(v.X, 0f, Friction * dt);
		}

		// гравитация
		if (!IsOnFloor())
			v.Y = Mathf.Min(v.Y + Gravity * dt, MaxFallSpeed);

		float fallSpeed = v.Y;

		CheckStompFall(dt, ref v);

		Velocity = v;
		MoveAndSlide();

		bool onFloor = IsOnFloor();

		// слезть с платформы вниз по кнопке «вниз»
		if (onFloor && Input.IsActionJustPressed("move_down"))
			TryDropThroughPlatforms();

		// приземление: только что коснулись пола после падения
		if (onFloor && !_wasOnFloor && fallSpeed > LandMinImpact)
			_landTimer = LandHoldTime;
		if (!onFloor)
			_landTimer = 0f;

		_wasOnFloor = onFloor;

		// анимация
		if (_landTimer > 0f)
		{
			_landTimer -= dt;
			PlayAll("land");
		}
		else if (!onFloor)
			PlayAll(fallSpeed < 0f ? "jump" : "fall");
		else if (Mathf.Abs(v.X) > 1f)
			PlayAll("run");
		else
			PlayAll("idle");

		_stompTimer = Mathf.Max(0f, _stompTimer - dt);

		UpdateFaceBlood();
		ApplyFacing();
		HandleShooting(dt);
	}

	// Если стоим на платформе — на время отключаем её коллизию,
	// чтобы игрок мог спрыгнуть сквозь неё вниз.
	private void TryDropThroughPlatforms()
	{
		bool onPlatform = false;

		for (int i = 0; i < GetSlideCollisionCount(); i++)
		{
			var collider = GetSlideCollision(i).GetCollider();
			if (collider is not Node node || !node.IsInGroup("platform"))
				continue;

			onPlatform = true;
			CollectCollisionShapes(node);
		}

		if (!onPlatform)
			return;

		foreach (var shape in _dropShapes)
		{
			if (IsInstanceValid(shape))
				shape.SetDeferred(CollisionShape2D.PropertyName.Disabled, true);
		}

		_dropTimer = DropThroughTime;
		Velocity = new Vector2(Velocity.X, Mathf.Max(Velocity.Y, 20f));
	}

	private void CollectCollisionShapes(Node node)
	{
		foreach (var child in node.GetChildren(true))
		{
			if (child is CollisionShape2D shape)
			{
				if (!_dropShapes.Contains(shape))
					_dropShapes.Add(shape);
			}
			else
			{
				CollectCollisionShapes(child);
			}
		}
	}

	private void TickDropThrough(float dt)
	{
		if (_dropTimer <= 0f)
			return;

		_dropTimer -= dt;
		if (_dropTimer > 0f)
			return;

		foreach (var shape in _dropShapes)
		{
			if (IsInstanceValid(shape))
				shape.SetDeferred(CollisionShape2D.PropertyName.Disabled, false);
		}
		_dropShapes.Clear();
	}

	// прыжок сверху на жука: урон + отскок
	private void OnStomp(Node2D body)
	{
		if (_stompTimer > 0f || Velocity.Y <= 0f)
			return;

		if (body is Beetle beetle)
			DoStomp(beetle);
	}

	// страховка от «проскока» сквозь жука на большой скорости
	private void CheckStompFall(float dt, ref Vector2 v)
	{
		if (_stompTimer > 0f || v.Y <= 0f)
			return;

		Vector2 from = GlobalPosition + new Vector2(0f, 10f);
		float reach = Mathf.Max(16f, v.Y * dt + 6f);

		var query = PhysicsRayQueryParameters2D.Create(from, from + new Vector2(0f, reach), 4);
		query.Exclude = new Godot.Collections.Array<Rid> { GetRid() };

		var hit = GetWorld2D().DirectSpaceState.IntersectRay(query);
		if (hit.Count > 0 && hit["collider"].As<GodotObject>() is Beetle beetle)
			v.Y = -ApplyStomp(beetle);
	}

	private void DoStomp(Beetle beetle)
	{
		Velocity = new Vector2(Velocity.X, -ApplyStomp(beetle));
	}

	// наносит урон и возвращает силу отскока (0, если удар уже был)
	private float ApplyStomp(Beetle beetle)
	{
		if (_stompTimer > 0f)
			return 0f;

		beetle.TakeDamage(1);
		_stompTimer = 0.25f;
		return StompBounce;
	}

	public bool IsDead => _dead;

	// Показать сюжетный текст через HUD (при подборе информационного предмета).
	public void ShowLore(string title, string text)
	{
		GetNodeOrNull<Hud>("Hud")?.ShowLore(title, text);
	}

	// жук реагирует на нажатие огня
	public bool IsShooting => _shooting;

	public int CurrentHealth => _hp;
	public int MaxHealthValue => MaxHealth;

	// Сколько баллонов показывать в HUD (округление вверх, без частичной заливки)
	public int AmmoTanks => Mathf.CeilToInt(_ammoTime / TankSeconds);
	public int MaxTankCount => MaxTanks;

	public void Heal(int amount)
	{
		if (amount <= 0 || _dead)
			return;

		int before = _hp;
		_hp = Mathf.Min(MaxHealth, _hp + amount);

		if (_hp != before)
		{
			SaveHealthState();
			HealthChanged?.Invoke();
		}
	}

	public void AddAmmo(int tanks)
	{
		if (tanks <= 0 || _dead)
			return;

		float before = _ammoTime;
		_ammoTime = Mathf.Min(MaxTanks * TankSeconds, _ammoTime + tanks * TankSeconds);

		if (!Mathf.IsEqualApprox(_ammoTime, before))
			AmmoChanged?.Invoke();
	}

	// урон игроку от жука
	public void TakeDamage(int amount, Vector2 from)
	{
		if (_dead || _invulnTimer > 0f || _stompTimer > 0f)
			return;

		_hp -= amount;
		_invulnTimer = InvulnerableTime;
		HealthChanged?.Invoke();

		// кровь на лице: 1 / 3 / 5 пикселей
		_hitsTaken++;
		if (BloodPixelCounts.Length > 0)
		{
			int i = Mathf.Clamp(_hitsTaken - 1, 0, BloodPixelCounts.Length - 1);
			AddFaceBlood(BloodPixelCounts[i]);
		}

		// отбрасывание от источника удара
		float dir = GlobalPosition.X < from.X ? -1f : 1f;
		Velocity = new Vector2(dir * HurtKnockback, -HurtKnockup);

		if (_hp <= 0)
			Die();
		else
			SaveHealthState();
	}

	private void SaveHealthState()
	{
		_carriedHealth = _hp;
		_carriedHits = _hitsTaken;
	}

	// Возвращаем кровь на лицо, если игрок пришёл с прошлого уровня раненным.
	private void RestoreFaceBlood()
	{
		if (_hitsTaken <= 0 || BloodPixelCounts.Length == 0)
			return;

		int hits = Mathf.Min(_hitsTaken, BloodPixelCounts.Length);
		for (int i = 0; i < hits; i++)
			AddFaceBlood(BloodPixelCounts[i]);
	}

	private void TickRecharge(float dt)
	{
		float maxAmmo = MaxTanks * TankSeconds;
		if (_ammoTime >= maxAmmo)
		{
			_rechargeTimer = 0f;
			return;
		}

		// во время огня заряд не восстанавливается
		if (_shooting)
			return;

		_rechargeTimer += dt;
		if (_rechargeTimer < RechargeTime)
			return;

		_rechargeTimer -= RechargeTime;
		_ammoTime = Mathf.Min(maxAmmo, _ammoTime + TankSeconds);
		AmmoChanged?.Invoke();
	}
	private void TickInvulnerability(float dt)
	{
		if (_invulnTimer <= 0f)
			return;

		_invulnTimer = Mathf.Max(0f, _invulnTimer - dt);

		bool visible = _invulnTimer <= 0f || Mathf.PosMod((int)(_invulnTimer * 16f), 2) == 0;
		SetBodyVisible(visible);
	}

	private void SetBodyVisible(bool visible)
	{
		if (_torso != null) _torso.Visible = visible;
		if (_legs != null) _legs.Visible = visible;
		if (_hands != null) _hands.Visible = visible;
		if (_weaponPivot != null) _weaponPivot.Visible = visible;
	}

	// мёртвый герой падает вниз, а не зависает
	private void TickDeathFall(float dt)
	{
		Vector2 v = Velocity;

		if (!IsOnFloor())
			v.Y = Mathf.Min(v.Y + Gravity * dt, MaxFallSpeed);
		else
			v.Y = 0f;

		v.X = Mathf.MoveToward(v.X, 0f, Friction * dt);

		Velocity = v;
		MoveAndSlide();

		UpdateFaceBlood();
	}

	// --- кровь на лице -----------------------------------------------------

	private void AddFaceBlood(int count)
	{
		if (_bloodPixel == null || _torso == null || _torso.SpriteFrames == null)
			return;

		var sample = GetFace(_torso.SpriteFrames, _torso.Animation, _torso.Frame, _faceCache);
		if (sample.Pixels.Length == 0)
			return;

		int guard = 0;
		while (_faceBlood.Count < count && guard++ < 200)
		{
			Vector2 pixel = sample.Pixels[GD.RandRange(0, sample.Pixels.Length - 1)];
			Vector2 offset = pixel - sample.Center;

			bool used = false;
			foreach (var o in _bloodOffsets)
			{
				if (o.DistanceSquaredTo(offset) < 0.25f)
				{
					used = true;
					break;
				}
			}
			if (used)
				continue;

			var blood = new Sprite2D
			{
				Texture = _bloodPixel,
				Centered = true,
			};
			_torso.AddChild(blood);

			_faceBlood.Add(blood);
			_bloodOffsets.Add(offset);
		}

		UpdateFaceBlood();
	}

	private void UpdateFaceBlood()
	{
		if (_faceBlood.Count == 0)
			return;

		AnimatedSprite2D sprite = _dead && _deathSprite != null ? _deathSprite : _torso;
		if (sprite == null || sprite.SpriteFrames == null)
			return;

		bool death = sprite == _deathSprite;
		var cache = death ? _deathFaceCache : _faceCache;
		var sample = GetFace(sprite.SpriteFrames, sprite.Animation, sprite.Frame, cache);
		bool flip = sprite.FlipH;

		for (int i = 0; i < _faceBlood.Count; i++)
		{
			Vector2 p = sample.Center + _bloodOffsets[i];
			if (flip)
				p.X = -p.X;

			_faceBlood[i].Position = p;
		}
	}

	private FaceSample GetFace(SpriteFrames frames, string anim, int frame,
		Dictionary<(string, int), FaceSample> cache)
	{
		if (!frames.HasAnimation(anim))
			anim = "default";
		if (!frames.HasAnimation(anim))
			return FallbackFace();

		int count = frames.GetFrameCount(anim);
		if (count <= 0)
			return FallbackFace();

		frame = Mathf.Clamp(frame, 0, count - 1);

		var key = (anim, frame);
		if (cache.TryGetValue(key, out var cached))
			return cached;

		var sample = SampleFace(frames, anim, frame);
		cache[key] = sample;
		return sample;
	}

	// ищем пиксели кожи лица на кадре, чтобы кровь садилась именно на лицо
	private FaceSample SampleFace(SpriteFrames frames, string anim, int frame)
	{
		Texture2D tex = frames.GetFrameTexture(anim, frame);
		if (tex == null)
			return FallbackFace();

		Image img;
		int ox = 0, oy = 0, w, h;

		if (tex is AtlasTexture atlas && atlas.Atlas != null)
		{
			img = atlas.Atlas.GetImage();
			Rect2 region = atlas.Region;
			ox = (int)region.Position.X;
			oy = (int)region.Position.Y;
			w = (int)region.Size.X;
			h = (int)region.Size.Y;
		}
		else
		{
			img = tex.GetImage();
			w = img?.GetWidth() ?? 0;
			h = img?.GetHeight() ?? 0;
		}

		if (img == null || w <= 0 || h <= 0)
			return FallbackFace();

		if (img.IsCompressed())
			img.Decompress();

		var pts = new List<Vector2>();
		int iw = img.GetWidth();
		int ih = img.GetHeight();

		for (int y = 0; y < h; y++)
		{
			for (int x = 0; x < w; x++)
			{
				int sx = ox + x;
				int sy = oy + y;
				if (sx < 0 || sy < 0 || sx >= iw || sy >= ih)
					continue;

				Color c = img.GetPixel(sx, sy);
				if (c.A < 0.5f)
					continue;
				if (Mathf.Abs(c.R * 255f - 235f) > 4f)
					continue;
				if (Mathf.Abs(c.G * 255f - 150f) > 4f)
					continue;
				if (Mathf.Abs(c.B * 255f - 95f) > 4f)
					continue;

				pts.Add(new Vector2(x - w * 0.5f + 0.5f, y - h * 0.5f + 0.5f));
			}
		}

		if (pts.Count == 0)
			return FallbackFace();

		Vector2 center = Vector2.Zero;
		foreach (var p in pts)
			center += p;
		center /= pts.Count;

		return new FaceSample(center, pts.ToArray());
	}

	// запасной вариант: пиксели лица из базового кадра 32×32
	private static FaceSample FallbackFace()
	{
		Vector2[] pixels =
		{
			new(14 - 15.5f, 7 - 15.5f),
			new(15 - 15.5f, 7 - 15.5f),
			new(17 - 15.5f, 7 - 15.5f),
			new(14 - 15.5f, 8 - 15.5f),
			new(15 - 15.5f, 8 - 15.5f),
			new(16 - 15.5f, 8 - 15.5f),
			new(17 - 15.5f, 8 - 15.5f),
			new(14 - 15.5f, 9 - 15.5f),
			new(15 - 15.5f, 9 - 15.5f),
			new(16 - 15.5f, 9 - 15.5f),
		};

		Vector2 center = Vector2.Zero;
		foreach (var p in pixels)
			center += p;
		center /= pixels.Length;

		return new FaceSample(center, pixels);
	}

	// Мгновенная смерть: используется KillZone и страховкой от падения.
	public void Kill()
	{
		if (_dead)
			return;

		Die();
	}

	private void Die()
	{
		_dead = true;
		_hp = 0;

		// После смерти следующий запуск уровня начинается с полным здоровьем.
		_carriedHealth = MaxHealth;
		_carriedHits = 0;
		Velocity = Vector2.Zero;
		HealthChanged?.Invoke();

		SetBodyVisible(false);
		_laser?.Deactivate();
		SilenceWelder();

		GetNodeOrNull<Area2D>("StompBox")
			?.SetDeferred(Area2D.PropertyName.Monitoring, false);

		float delay = 1.2f;

		if (_deathSprite != null)
		{
			_deathSprite.Visible = true;
			_deathSprite.FlipH = _facingLeft;
			_deathSprite.Play("default");

			// переносим кровь с лица на анимацию смерти
			foreach (var blood in _faceBlood)
			{
				blood.GetParent()?.RemoveChild(blood);
				_deathSprite.AddChild(blood);
			}

			int count = _deathSprite.SpriteFrames.GetFrameCount("default");
			float fps = (float)_deathSprite.SpriteFrames.GetAnimationSpeed("default");
			if (count > 0 && fps > 0f)
				delay = count / fps + 0.6f;
		}

		var timer = GetTree().CreateTimer(delay);
		timer.Timeout += () => GetTree().ReloadCurrentScene();
	}

	private void HandleShooting(float dt)
	{
		_fireTimer = Mathf.Max(0f, _fireTimer - dt);

		// огонь только при наличии топлива в баллонах
		bool firing = _shooting && _ammoTime > 0f;
		UpdateWelderSound(firing, dt);

		if (_arc != null)
			_arc.Visible = firing;

		if (!firing)
		{
			_laser?.Deactivate();
			return;
		}

		// непрерывный расход: 1 баллон = TankSeconds
		int tanksBefore = AmmoTanks;
		_ammoTime = Mathf.Max(0f, _ammoTime - dt);
		if (AmmoTanks != tanksBefore)
			AmmoChanged?.Invoke();

		if (_ammoTime <= 0f)
		{
			_arc.Visible = false;
			_laser?.Deactivate();
			return;
		}

		// луч каждый кадр привязан к соплу
		UpdateLaser();

		if (_fireTimer > 0f)
			return;

		_fireTimer = FireCooldown;
		PlayRecoil();

		if (_laserHit is Beetle beetle)
			beetle.TakeDamage(1);

		// Ломаемые пропсы не останавливают луч — ломаем все, что он задел.
		foreach (var prop in _laserPropHits)
		{
			if (!IsInstanceValid(prop))
				continue;

			if (prop is Terminal terminal)
				terminal.Break();
			else if (prop is Box box)
				box.Break();
		}
	}

	private void UpdateLaser()
	{
		if (_laser == null || !IsInstanceValid(_laser))
		{
			if (_laserScene == null)
				return;

			var parent = GetParent();
			if (parent == null)
				return;

			_laser = _laserScene.Instantiate<Laser>();
			parent.AddChild(_laser);
		}

		Vector2 from = _muzzle.GlobalPosition.Round();
		Vector2 dir = AimDirection();

		// Сначала ограничиваем луч краем экрана, и только потом бросаем физический луч
		// на эту же длину. Иначе урон достаёт врагов за пределами видимой области.
		float maxLength = Mathf.Min(LaserRange, DistanceToScreenEdge(from, dir));

		// Дуло вынесено вперёд от тела. Если встать вплотную к стене, дуло окажется
		// уже за её поверхностью, и луч, начатый из дула, пройдёт сквозь стену.
		// Поэтому стартуем луч чуть позади дула (в районе тела) и вычитаем этот запас.
		float backoff = from.DistanceTo(GlobalPosition) + 6f;
		Vector2 rayFrom = from - dir * backoff;

		var query = PhysicsRayQueryParameters2D.Create(
			rayFrom, rayFrom + dir * (backoff + maxLength), LaserMask);
		query.CollideWithAreas = true;
		query.Exclude = new Godot.Collections.Array<Rid> { GetRid() };

		var hit = GetWorld2D().DirectSpaceState.IntersectRay(query);

		float length = maxLength;
		_laserHit = null;

		if (hit.Count > 0)
		{
			// Переводим попадание обратно в дистанцию от дула.
			float ahead = rayFrom.DistanceTo((Vector2)hit["position"]) - backoff;
			if (ahead <= 0.5f)
			{
				// Стена оказалась позади дула (стоим вплотную) — луч не выпускаем.
				length = 0f;
			}
			else
			{
				length = Mathf.Min(length, ahead);
				_laserHit = hit["collider"].As<GodotObject>();
			}
		}

		CollectPropHits(from, dir, length);

		_laser.Activate(from, dir.Angle(), length);
	}

	// Ищем все ломаемые пропсы на пути луча. Они не укорачивают луч,
	// поэтому запрос отдельный — по их собственному слою.
	private void CollectPropHits(Vector2 from, Vector2 dir, float length)
	{
		_laserPropHits.Clear();
		if (length <= 0f)
			return;

		var space = GetWorld2D().DirectSpaceState;
		var excluded = new Godot.Collections.Array<Rid>();

		// Пропсов на линии может быть несколько — выбиваем их по одному.
		for (int i = 0; i < 32; i++)
		{
			var query = PhysicsRayQueryParameters2D.Create(from, from + dir * length, PropHitMask);
			query.CollideWithAreas = true;
			query.CollideWithBodies = false;
			query.Exclude = excluded;

			var hit = space.IntersectRay(query);
			if (hit.Count == 0)
				break;

			var collider = hit["collider"].As<GodotObject>();
			if (collider == null)
				break;

			if (!_laserPropHits.Contains(collider))
				_laserPropHits.Add(collider);

			excluded.Add(hit["rid"].As<Rid>());
		}
	}

	private float DistanceToScreenEdge(Vector2 from, Vector2 dir)
	{
		if (_camera == null)
			return LaserRange;

		Vector2 center = _camera.GetScreenCenterPosition();
		Vector2 size = GetViewport().GetVisibleRect().Size / _camera.Zoom;
		Rect2 rect = new Rect2(center - size * 0.5f, size);

		float tx = float.PositiveInfinity;
		float ty = float.PositiveInfinity;

		if (Mathf.Abs(dir.X) > 0.0001f)
			tx = (dir.X > 0f ? rect.End.X - from.X : rect.Position.X - from.X) / dir.X;

		if (Mathf.Abs(dir.Y) > 0.0001f)
			ty = (dir.Y > 0f ? rect.End.Y - from.Y : rect.Position.Y - from.Y) / dir.Y;

		float t = Mathf.Min(tx, ty);
		if (float.IsInfinity(t) || float.IsNaN(t))
			return LaserRange;

		return Mathf.Max(0f, t);
	}

	private void PlayRecoil()
	{
		_recoil.Position = Vector2.Zero;
		var t = CreateTween();
		t.TweenProperty(_recoil, "position:x", -3f, 0.04);
		t.TweenProperty(_recoil, "position:x", 0f, 0.10);
	}
}
