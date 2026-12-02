using Godot;

public partial class Laser : Node2D
{
	[Export] public Color BeamColor = new Color("24feff");
	[Export] public float PulseSpeed = 700f;   // px в секунду
	[Export] public float PulseGap = 0.14f;    // пауза между пульсациями

	private Sprite2D _pulse;
	private float _length;
	private bool _active;
	private float _pulseT;
	private float _pulseWait;

	// вызывается каждый кадр, пока луч включён
	public void Activate(Vector2 origin, float rotation, float length)
	{
		if (!Visible)
			Visible = true;

		GlobalPosition = origin;
		Rotation = rotation;

		length = Mathf.Max(1f, length);
		if (!Mathf.IsEqualApprox(length, _length))
		{
			_length = length;
		}
		QueueRedraw();

		if (!_active)
		{
			_active = true;
			_pulseT = 0f;
			_pulseWait = 0f;
		}

		// если луч стал короче пульсации — держим её на конце
		if (_pulseT > _length)
			_pulseT = _length;
	}

	public void Deactivate()
	{
		if (!_active)
			return;

		_active = false;
		Visible = false;
		if (_pulse != null)
			_pulse.Visible = false;
	}

	public override void _Ready()
	{
		_pulse = GetNodeOrNull<Sprite2D>("Pulse");
		if (_pulse != null)
			_pulse.Visible = false;
		Visible = false;
	}

	public override void _Process(double delta)
	{
		if (!_active || _pulse == null)
			return;

		float dt = (float)delta;

		if (_pulseWait > 0f)
		{
			_pulseWait -= dt;
			_pulse.Visible = false;
			return;
		}

		_pulse.Visible = true;
		_pulseT += PulseSpeed * dt;

		if (_pulseT >= _length)
		{
			_pulseT = _length;
			_pulseWait = PulseGap;
		}

		_pulse.Position = new Vector2(_pulseT, 0f);
	}

	public override void _Draw()
	{
		// ядро луча — ровно 1 px
		DrawRect(new Rect2(0f, 0f, _length, 1f), BeamColor);

		// слабое свечение сверху и снизу
		var glow = new Color(BeamColor, 0.35f);
		DrawRect(new Rect2(0f, -1f, _length, 1f), glow);
		DrawRect(new Rect2(0f, 1f, _length, 1f), glow);
	}
}
