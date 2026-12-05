using Godot;

// Режет горизонтальную PNG-полосу на кадры и собирает SpriteFrames.
// Нужен, чтобы анимированные спрайты из Aseprite не зависели от настроек импорта.
public static class SpriteSheetUtil
{
	public static SpriteFrames BuildStrip(string path, int frameWidth, int frameHeight, float fps)
	{
		var frames = new SpriteFrames();
		frames.SetAnimationSpeed("default", fps);
		frames.SetAnimationLoopMode("default", SpriteFrames.LoopMode.Linear);

		var texture = GD.Load<Texture2D>(path);
		if (texture == null)
		{
			GD.PushError($"SpriteSheetUtil: не найдена текстура {path}");
			return frames;
		}

		int count = Mathf.Max(1, texture.GetWidth() / frameWidth);
		for (int i = 0; i < count; i++)
		{
			var atlas = new AtlasTexture
			{
				Atlas = texture,
				Region = new Rect2(i * frameWidth, 0, frameWidth, frameHeight)
			};
			frames.AddFrame("default", atlas);
		}

		return frames;
	}
}
