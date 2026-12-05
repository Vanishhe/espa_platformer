using Godot;

// Труп-декор. Anchored по нижнему краю, чтобы ставить прямо на пол.
public partial class Corpse : Sprite2D
{
	[Export] public Texture2D SpriteTexture;

	public override void _Ready()
	{
		if (SpriteTexture == null)
			return;

		Texture = SpriteTexture;
		Centered = false;
		Offset = new Vector2(-SpriteTexture.GetWidth() / 2f, -SpriteTexture.GetHeight());
	}
}
