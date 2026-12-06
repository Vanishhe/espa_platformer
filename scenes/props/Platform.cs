using Godot;

// Платформа из готовых тайлов: левый край + N средних + правый край.
// Origin находится в верхнем левом углу: верхняя поверхность — это y = 0,
// поэтому платформу удобно ставить по сетке 32 px.
// Дочерние узлы создаются кодом (в том числе в редакторе), чтобы сцена
// оставалась чистой: меняешь Segments в инспекторе — платформа сразу
// нужной длины.
[Tool]
public partial class Platform : StaticBody2D
{
	private const string LeftPath = "res://sprites/props/platforms/platform_left_tile.png";
	private const string MiddlePath = "res://sprites/props/platforms/platform_tile.png";
	private const string RightPath = "res://sprites/props/platforms/platform_right_tile.png";

	private const float TileWidth = 32f;
	// Толщина верхней доски: по ней и ходим. Стойка-раскос снизу не мешает.
	private const float TopHeight = 9f;

	private int _segments = 3;

	[Export(PropertyHint.Range, "2,64,1")]
	public int Segments
	{
		get => _segments;
		set
		{
			_segments = Mathf.Max(2, value);
			Rebuild();
		}
	}

	private bool _oneWay = true;

	// true — можно запрыгивать снизу и проходить сквозь платформу.
	[Export]
	public bool OneWay
	{
		get => _oneWay;
		set
		{
			_oneWay = value;
			if (_collision != null)
				_collision.OneWayCollision = _oneWay;
		}
	}

	private Sprite2D _left;
	private Sprite2D _right;
	private readonly Godot.Collections.Array<Sprite2D> _middles = new();
	private CollisionShape2D _collision;

	public override void _Ready()
	{
		// По этой группе игрок понимает, что стоит на платформе, и умеет
		// слезать с неё вниз по кнопке «вниз».
		AddToGroup("platform");
		Rebuild();
	}

	private void Rebuild()
	{
		if (!IsInsideTree())
			return;

		int segments = Mathf.Max(2, _segments);
		float width = segments * TileWidth;

		EnsureVisuals(segments);

		_left.Position = new Vector2(0f, 0f);
		_right.Position = new Vector2((segments - 1) * TileWidth, 0f);
		for (int i = 0; i < _middles.Count; i++)
			_middles[i].Position = new Vector2((1 + i) * TileWidth, 0f);

		EnsureCollision(width);
	}

	private void EnsureVisuals(int segments)
	{
		var leftTex = GD.Load<Texture2D>(LeftPath);
		var midTex = GD.Load<Texture2D>(MiddlePath);
		var rightTex = GD.Load<Texture2D>(RightPath);

		if (_left == null || !IsInstanceValid(_left))
		{
			_left = NewSprite("__Left", leftTex);
			_left.Texture = leftTex;
		}

		if (_right == null || !IsInstanceValid(_right))
		{
			_right = NewSprite("__Right", rightTex);
			_right.Texture = rightTex;
		}

		int needed = Mathf.Max(0, segments - 2);
		while (_middles.Count < needed)
		{
			var mid = NewSprite("__Middle" + _middles.Count, midTex);
			mid.Texture = midTex;
			_middles.Add(mid);
		}

		while (_middles.Count > needed)
		{
			int last = _middles.Count - 1;
			if (IsInstanceValid(_middles[last]))
				_middles[last].QueueFree();
			_middles.RemoveAt(last);
		}

		_left.Texture = leftTex;
		_right.Texture = rightTex;
		foreach (var mid in _middles)
			mid.Texture = midTex;
	}

	private Sprite2D NewSprite(string nodeName, Texture2D tex)
	{
		var sprite = new Sprite2D
		{
			Name = nodeName,
			Centered = false,
			Texture = tex,
		};
		// Internal: не сохраняется в .tscn и не засоряет дерево сцены.
		AddChild(sprite, false, InternalMode.Back);
		return sprite;
	}

	private void EnsureCollision(float width)
	{
		if (_collision == null || !IsInstanceValid(_collision))
		{
			_collision = new CollisionShape2D
			{
				Name = "__Collision",
				Shape = new RectangleShape2D(),
			};
			AddChild(_collision, false, InternalMode.Back);
		}

		if (_collision.Shape is RectangleShape2D rect)
			rect.Size = new Vector2(width, TopHeight);

		// Центр прямоугольника, чтобы его верх совпал с y = 0.
		_collision.Position = new Vector2(width * 0.5f, TopHeight * 0.5f);
		_collision.OneWayCollision = _oneWay;
		_collision.OneWayCollisionMargin = 1f;
	}
}
