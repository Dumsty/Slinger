using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Shows a slider's current value as text next to it (for example
/// "2.5", "90°" or "75%"), so players can see exactly what they picked.
/// Put it on a TextMeshPro text object and drag the slider in.
/// </summary>
[RequireComponent(typeof(TMP_Text))]
public class SliderValueText : MonoBehaviour
{
    public enum Format { OneDecimal, WholeNumber, Percent }

    public Slider slider;
    public Format format = Format.OneDecimal;
    [Tooltip("Added after the number, e.g. ° for field of view.")]
    public string suffix = "";

    TMP_Text text;

    void Awake()
    {
        text = GetComponent<TMP_Text>();
        if (slider == null) slider = GetComponentInParent<Slider>();
    }

    void OnEnable()
    {
        if (slider == null) return;
        slider.onValueChanged.AddListener(Refresh);
        Refresh(slider.value);
    }

    void Start()
    {
        // SettingsMenu sets some slider values in its own Start(), after our
        // OnEnable, so refresh once more to show the real value.
        if (slider != null) Refresh(slider.value);
    }

    void OnDisable()
    {
        if (slider != null) slider.onValueChanged.RemoveListener(Refresh);
    }

    void Refresh(float value)
    {
        if (text == null) return;
        switch (format)
        {
            case Format.Percent:     text.text = Mathf.RoundToInt(value * 100f) + "%"; break;
            case Format.WholeNumber: text.text = Mathf.RoundToInt(value) + suffix; break;
            default:                 text.text = value.ToString("0.0") + suffix; break;
        }
    }
}
