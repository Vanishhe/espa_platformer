using Godot;
using System.Collections.Generic;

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
	// 1 = стены, 2 = жуки
	[Export] public uint LaserMask = 3;
	// насколько можно отклонить ствол от горизонта, в градусах
	[Export(PropertyHint.Range, "0,80,1,degrees")] public float MaxAimDegrees = 15f;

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
	private float _fireTimer;

	private Vector2 _pivotHome;
	private bool _facingLeft;
	private bool _aimLeft;
	private bool _shooting;
	private float _aimAngle;
	private bool _wasOnFloor = true;
	private float _landTimer;
	private float _coyote;
	private float _buffer;

	// кэш вертикальной позиции кисти для каждой (анимация, кадр)
	private readonly Dictionary<(string, int), float> _gripYCache = new();
	private float _refGripY;
	private bool _refReady;
	private float _handOffsetY;

	public override void _Ready()
	{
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

		ApplyFacing();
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
		Vector2 v = Velocity;

		_shooting = Input.IsActionPressed("shoot");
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

		Velocity = v;
		MoveAndSlide();

		bool onFloor = IsOnFloor();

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

		ApplyFacing();
		HandleShooting(dt);
	}

	private void HandleShooting(float dt)
	{
		_fireTimer = Mathf.Max(0f, _fireTimer - dt);

		bool firing = _shooting;

		if (_arc != null)
			_arc.Visible = firing;

		if (!firing)
		{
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

		var query = PhysicsRayQueryParameters2D.Create(from, from + dir * LaserRange, LaserMask);
		query.CollideWithAreas = true;
		query.Exclude = new Godot.Collections.Array<Rid> { GetRid() };

		var hit = GetWorld2D().DirectSpaceState.IntersectRay(query);

		_laserHit = hit.Count > 0 ? hit["collider"].As<GodotObject>() : null;

		// луч не выходит за границу экрана
		float length = Mathf.Min(LaserRange, DistanceToScreenEdge(from, dir));
		if (hit.Count > 0)
			length = Mathf.Min(length, (int)Mathf.Round(from.DistanceTo((Vector2)hit["position"])));

		_laser.Activate(from, dir.Angle(), length);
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
