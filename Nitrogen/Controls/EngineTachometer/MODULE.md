# Тахометр двигателя

## Назначение
Контрол Avalonia отображает RPM, полученные через привязку CurrentRPM к Pump1Rpm. Транспорт и достоверность телеметрии находятся вне модуля.

## Внутренний граф

```mermaid
graph TD
    Engine --> Control[TachometerControl]
    Control --> Animation[TachometerAnimation]
    Animation -->|RPM через callback| Control
    Control --> Scale[TachometerScale]
    Control --> Needle[TachometerNeedle]
    Control --> Hub[TachometerHub]
    Scale --> Parameters[TachometerParameters]
    Needle --> Parameters
    Control -. DEBUG .-> Diagnostics[TachometerDiagnostics]
    Needle -. DEBUG .-> Diagnostics
```

## Карта исходников

| Файл | Ответственность |
|---|---|
| TachometerControl.cs | Публичный API, композиция и жизненный цикл |
| TachometerAnimation.cs | Таймер 33 мс, линейная интерполяция 300 мс |
| TachometerScale.cs | Шкала, красная зона, кеш подписей |
| TachometerNeedle.cs | Поворот и кеш геометрии по размеру |
| TachometerHub.cs | Неподвижная ступица |
| TachometerParameters.cs | Общие пределы RPM и углов |
| TachometerDiagnostics.cs | DEBUG-статистика на экземпляр |

## Контракт и жизненный цикл
CurrentRPM и CurrentRPMProperty сохранены. При присоединении к визуальному дереву положение синхронизируется с текущим конечным значением RPM (при неконечном значении используется минимум). При отсоединении таймер останавливается. Все операции с визуальными слоями выполняются на UI-потоке.

## Производительность
Шкала и ступица не инвалидируются при изменении RPM. Геометрия стрелки пересоздаётся при изменении размера. Диагностика исключена из Release. До рефакторинга измерено 1104 B на обновление после прогрева; требуется повторная проверка. Измерения не включают растеризацию Skia и работу композитора.

## Ограничения
Пропорциональное масштабирование всех элементов, достоверность телеметрии и испытания ARM64 остаются отдельными задачами. Внешний вид и алгоритм анимации при рефакторинге не меняются.
