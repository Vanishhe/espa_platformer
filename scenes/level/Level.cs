using Godot;

// Корневой узел уровня. Сам никого не телепортирует: за переход отвечают
// пропсы Gate, которые берут путь отсюда, если у них не задан свой TargetScenePath.
public partial class Level : Node2D
{
	// Куда ведут ворота этого уровня.
	[Export] public string NextScenePath = "";
}
