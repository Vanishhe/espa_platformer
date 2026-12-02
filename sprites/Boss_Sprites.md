---
type: sprite_bank
name: Спрайты босса
aliases:
- Boss Sprites
- Босс
tags:
- espa
- assets
- sprites
---
# Спрайты босса

Спрайт-листы матки и яйца.

## Спрайт-листы

| Сущность | Текстура | Размер | Плейсхолдер |
|---|---|---|---|
| Boss Queen | res://assets/sprites/boss/queen.png | 128, 96 | #5a2d5a |
| Boss Egg | res://assets/sprites/boss/egg.png | 24, 32 | #c2b280 |

## Анимации

### Boss Queen

| Анимация | Ряд | Кадры | FPS | Цикл |
|---|---|---|---|---|
| idle | 0 | 6 | 8.0 | да |
| reposition | 1 | 4 | 10.0 | да |
| charge_windup | 2 | 3 | 10.0 | нет |
| charge | 3 | 4 | 14.0 | да |
| spit | 4 | 5 | 12.0 | нет |
| lay_egg | 5 | 4 | 10.0 | нет |
| hurt | 6 | 2 | 12.0 | нет |
| death | 7 | 8 | 8.0 | нет |

### Boss Egg

| Анимация | Ряд | Кадры | FPS | Цикл |
|---|---|---|---|---|
| idle | 0 | 4 | 6.0 | да |
| hatch | 1 | 5 | 10.0 | нет |
| destroy | 2 | 4 | 12.0 | нет |

## Связанные заметки

- [[sprites|Спрайты]]
- [[assets|Ассеты]]
