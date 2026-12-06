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

	// Сюжетная плашка внизу экрана: показывается при подборе записок/инфо.
	private Label _loreLabel;
	private Label _loreHint;
	private float _loreTimer;
	private Vector2 _viewSize;

	public override void _Ready()
	{
		_hpFull = SpriteSheetUtil.BuildStrip("res://sprites/ui/hp_full.png", Cell, Cell, 10f);
		_hpEmpty = SpriteSheetUtil.BuildStrip("res://sprites/ui/hp_empty.png", Cell, Cell, 1f);
		_tankFull = SpriteSheetUtil.BuildStrip("res://sprites/ui/hud_welder.png", Cell, Cell, 10f);
		_tankEmpty = SpriteSheetUtil.BuildStrip("res://sprites/ui/hud_welder_empty.png", Cell, Cell, 1f);
		_weaponFrames = _tankFull;

		// HUD может быть дочерним узлом игрока: тогда его _Ready выполняется
		// раньше, чем у Player, и HP/патроны ещё не готовы. Ждём кадр.
		Callable.From(Init).CallDeferred();
	}

	private void Init()
	{
		_player = GetParent() as Player;
		if (_player == null)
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

		BuildLore();
	}

	private void BuildLore()
	{
		_viewSize = GetViewport().GetVisibleRect().Size;

		var style = new StyleBoxFlat
		{
			BgColor = new Color(0f, 0f, 0f, 0.82f),
		};
		style.SetContentMarginAll(5f);

		_loreLabel = new Label
		{
			Visible = false,
			Position = new Vector2(6f, _viewSize.Y - 76f),
			Size = new Vector2(_viewSize.X - 12f, 70f),
			AutowrapMode = TextServer.AutowrapMode.WordSmart,
			VerticalAlignment = VerticalAlignment.Top,
			HorizontalAlignment = HorizontalAlignment.Left,
			MouseFilter = Control.MouseFilterEnum.Ignore,
		};
		_loreLabel.AddThemeStyleboxOverride("normal", style);
		_loreLabel.AddThemeColorOverride("font_color", new Color(0.88f, 0.94f, 0.9f));
		_loreLabel.AddThemeFontSizeOverride("font_size", 9);
		AddChild(_loreLabel);

		// Подсказка в правом верхнем углу плашки: чем закрыть.
		_loreHint = new Label
		{
			Visible = false,
			Size = new Vector2(64f, 12f),
			Text = "E — закрыть",
			HorizontalAlignment = HorizontalAlignment.Right,
			MouseFilter = Control.MouseFilterEnum.Ignore,
		};
		_loreHint.AddThemeColorOverride("font_color", new Color(0.62f, 0.72f, 0.66f));
		_loreHint.AddThemeFontSizeOverride("font_size", 8);
		AddChild(_loreHint);
	}

	public void ShowLore(string title, string text)
	{
		if (_loreLabel == null)
			return;

		bool hasTitle = !string.IsNullOrWhiteSpace(title);
		bool hasText = !string.IsNullOrWhiteSpace(text);

		if (!hasTitle && !hasText)
			return;

		string body = text ?? "";
		if (hasTitle && hasText)
			body = title + "\n" + text;
		else if (hasTitle)
			body = title;

		_loreLabel.Text = body;
		_loreLabel.Visible = true;

		// Плашка растёт под длину записки, чтобы текст не обрезался.
		float width = _viewSize.X - 12f;
		_loreLabel.Size = new Vector2(width, 10f);
		int lines = Mathf.Max(_loreLabel.GetLineCount(), 1);
		float lineHeight = _loreLabel.GetLineHeight();
		float height = Mathf.Clamp(lines * lineHeight + 12f, 46f, _viewSize.Y - 20f);
		_loreLabel.Size = new Vector2(width, height);
		_loreLabel.Position = new Vector2(6f, _viewSize.Y - height - 6f);

		if (_loreHint != null)
		{
			_loreHint.Visible = true;
			_loreHint.Position = new Vector2(
				_loreLabel.Position.X + width - _loreHint.Size.X - 6f,
				_loreLabel.Position.Y + 2f);
		}

		// Время чтения зависит от длины текста: примерно 0.07 с на символ.
		float readTime = Mathf.Clamp(body.Length * 0.07f, 4f, 26f);
		_loreTimer = readTime;
	}

	private void HideLore()
	{
		_loreTimer = 0f;
		if (_loreLabel != null)
			_loreLabel.Visible = false;
		if (_loreHint != null)
			_loreHint.Visible = false;
	}

	public override void _Process(double delta)
	{
		if (_loreTimer <= 0f)
			return;

		// E (физическая клавиша) закрывает плашку досрочно.
		if (Input.IsActionJustPressed("interact"))
		{
			HideLore();
			return;
		}

		_loreTimer -= (float)delta;
		if (_loreTimer <= 0f)
			HideLore();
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
