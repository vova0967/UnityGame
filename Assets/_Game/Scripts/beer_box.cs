using UnityEngine;

public class beer_box : MonoBehaviour
{
    private Button_Manager _buttonManager; // Кэшируем кнопку

    [Header("Bottles Settings")]
    public GameObject bottlePrefab; // Префаб бутылки, которую спавним
    public GameObject[] visualBottles; // Бутылки, которые стоят в ящике (визуал)
    public int currentCount = 20;

    void Start()
    {
        _buttonManager = GetComponent<Button_Manager>();

        // На случай, если массив в инспекторе больше/меньше счетчика
        if (visualBottles != null)
            currentCount = visualBottles.Length;
    }

    void Update()
    {
        // Используем кнопку как триггер (событие)
        if (_buttonManager.vkl)
        {
            _buttonManager.vkl = false; // Сразу сбрасываем флаг
            TrySpawnBottle();
        }
    }

    private void TrySpawnBottle()
    {
        if (currentCount > 0)
        {
            // 1. Уменьшаем счетчик (индекс в массиве всегда на 1 меньше количества)
            currentCount--;

            // 2. Скрываем визуальную бутылку в ящике (если ссылка есть)
            if (visualBottles != null && visualBottles[currentCount] != null)
            {
                visualBottles[currentCount].SetActive(false);
            }

            // 3. Спавним реальный объект
            // Используем transform.up * 0.2f, чтобы бутылка всегда появлялась "сверху" ящика, 
            // даже если он перевернут или лежит на боку.
            Vector3 spawnPos = transform.position + (transform.up * 0.2f);
            Instantiate(bottlePrefab, spawnPos, transform.rotation);
        }
        else
        {
            // Если бутылки кончились, можно добавить звук "пусто"
            Debug.Log("Ящик пуст!");
        }
    }
}