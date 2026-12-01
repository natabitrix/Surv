using Assets.Scripts.Creatures;
using UnityEngine;

public class HealthMaterialBlender : MonoBehaviour
{
    // [Header("Настройки")]
    // [SerializeField] private Renderer targetRenderer;
    // [SerializeField] private string blendParameter = "_DamageBlend";
    // [SerializeField] private string intensityParameter = "_DamageIntensity";

    // [Header("Визуал")]
    // [Tooltip("Усиление эффекта повреждений (1 = как в текстуре, 2 = вдвое ярче)")]
    // [SerializeField] private float damageIntensity = 1.5f;

    // [Tooltip("Как часто проверять здоровье (0.05 = 20 раз в сек, достаточно)")]
    // [SerializeField] private float checkInterval = 0.1f;

    // Настройки
    private Renderer targetRenderer;
    private string blendParameter = "_DamageBlend";
    private string intensityParameter = "_DamageIntensity";

    // Визуал
    //Усиление эффекта повреждений (1 = как в текстуре, 2 = вдвое ярче)
    private float damageIntensity = 1.5f;

    //Как часто проверять здоровье (0.05 = 20 раз в сек, достаточно)
    private float checkInterval = 0.1f;


    private Creature _entity;
    private MaterialPropertyBlock _block;
    private int _blendID;
    private int _intensityID;
    private float _nextCheckTime;
    private float _lastRatio = -1f;

    private void Awake()
    {
        _entity = GetComponent<Creature>();
        if (_entity == null) {Debug.LogError($"HealthMaterialBlender нет Creature на {gameObject.name}"); return;}

        // if (targetRenderer == null) targetRenderer = GetComponent<Renderer>();
        targetRenderer = GetComponentInChildren<Renderer>();

        _block = new MaterialPropertyBlock();
        _blendID = Shader.PropertyToID(blendParameter);
        _intensityID = Shader.PropertyToID(intensityParameter);

        // Применяем интенсивность один раз при старте
        _block.SetFloat(_intensityID, damageIntensity);
        targetRenderer.SetPropertyBlock(_block);

        _nextCheckTime = Time.time;
    }

    private void Update()
    {
        if (_entity == null) return;

        if (Time.time < _nextCheckTime) return;
        _nextCheckTime = Time.time + checkInterval;

        float max = _entity.GetMaxHealth();
        float cur = _entity.GetHealth();
        if (max <= 0f) return;

        float ratio = Mathf.Clamp01(cur / max);

        // Обновляем материал только при реальном изменении здоровья
        if (Mathf.Abs(ratio - _lastRatio) > 0.005f)
        {
            _lastRatio = ratio;
            float blend = 1f - ratio; // 🔥 Прямая линейная зависимость
            _block.SetFloat(_blendID, blend);
            targetRenderer.SetPropertyBlock(_block);
        }
    }
}