using System.Collections.Generic;
using Godot;

public partial class Hud : CanvasLayer
{
	private const int Cell = 8;
	private const int Gap = 1;

	private readonly List<AnimatedSprite2D> _hearts = new();
	private readonly List<AnimatedSprite2D> _tanks = new();

	private Player _player;
	private AnimatedSprite2D _weapon;

	private SpriteFrames _hpFull;
	private SpriteFrames _hpEmpty;
	private SpriteFrames _tankFull;
	private SpriteFrames _tankEmpty;
	private SpriteFrames _weaponFrames;

	private int _lastHealth = -1;
	private int _lastTanks = -1;

	public override void _Ready()
	{
		_hpFull = SpriteSheetUtil.BuildStrip("res://sprites/ui/hp_full.png", Cell, Cell, 10f);
		_hpEmpty = SpriteSheetUtil.BuildStrip("res://sprites/ui/hp_empty.png", Cell, Cell, 1f);
		_tankFull = SpriteSheetUtil.BuildStrip("res://sprites/ui/hud_welder.png", Cell, Cell, 10f);
		_tankEmpty = SpriteSheetUtil.BuildStrip("res://sprites/ui/hud_welder_empty.png", Cell, Cell, 1f);
		_weaponFrames = _tankFull;

		_player = GetTree().GetFirstNodeInGroup("player") as Player;
		if (_player == null)
		{
			GD.PushWarning("Hud: в группе player нет Player");
			return;
		}

		Build();
		_player.HealthChanged += RefreshHealth;
		_player.AmmoChanged += RefreshAmmo;
		RefreshHealth();
		RefreshAmmo();
	}

	public override void _ExitTree()
	{
		if (_player != null && IsInstanceValid(_player))
		{
			_player.HealthChanged -= RefreshHealth;
			_player.AmmoChanged -= RefreshAmmo;
		}
	}

	private void Build()
	{
		Vector2 view = GetViewport().GetVisibleRect().Size;

		for (int i = 0; i < _player.MaxHealth; i++)
		{
			var heart = new AnimatedSprite2D
			{
				SpriteFrames = _hpFull,
				Centered = false,
				Position = new Vector2(4 + i * (Cell + Gap), 4)
			};
			heart.Play("default");
			AddChild(heart);
			_hearts.Add(heart);
		}

		_weapon = new AnimatedSprite2D
		{
			SpriteFrames = _weaponFrames,
			Centered = false,
			Scale = new Vector2(2f, 2f),
			Position = new Vector2(view.X - 4 - Cell * 2, 4)
		};
		_weapon.Play("default");
		AddChild(_weapon);

		int tankCount = _player.MaxTankCount;
		float rowWidth = tankCount * Cell + (tankCount - 1) * Gap;
		float startX = view.X - 4 - rowWidth;
		float y = 4 + Cell * 2 + 2;

		for (int i = 0; i < tankCount; i++)
		{
			var tank = new AnimatedSprite2D
			{
				SpriteFrames = _tankFull,
				Centered = false,
				Position = new Vector2(startX + i * (Cell + Gap), y)
			};
			tank.Play("default");
			AddChild(tank);
			_tanks.Add(tank);
		}
	}

	private void RefreshHealth()
	{
		if (_player == null)
			return;

		int health = _player.CurrentHealth;
		if (health == _lastHealth)
			return;

		_lastHealth = health;

		for (int i = 0; i < _hearts.Count; i++)
		{
			bool full = i < health;
			_hearts[i].SpriteFrames = full ? _hpFull : _hpEmpty;
			_hearts[i].Play("default");
		}
	}

	private void RefreshAmmo()
	{
		if (_player == null)
			return;

		int fullTanks = _player.AmmoTanks;
		if (fullTanks == _lastTanks)
			return;

		_lastTanks = fullTanks;

		for (int i = 0; i < _tanks.Count; i++)
		{
			bool full = i < fullTanks;
			_tanks[i].SpriteFrames = full ? _tankFull : _tankEmpty;
			_tanks[i].Play("default");
		}
	}
}
