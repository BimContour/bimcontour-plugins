const { test, expect } = require('@playwright/test');

test('gallery shows component states and theme and width switches', async ({ page }) => {
    await page.goto('/');
    await expect(page.getByRole('heading', { name: 'Галерея компонентов' })).toBeVisible();
    await expect(page.getByText('Готово: обработано 12 элементов.')).toBeVisible();
    await expect(page.getByText('Ошибка: не удалось записать параметр.')).toBeVisible();
    await expect(page.getByText('Идёт расчёт…')).toBeVisible();
    await expect(page.getByText('Баннер скрыт: сообщения нет, операция не выполняется.')).toBeVisible();
    await expect(page).toHaveScreenshot('gallery-light-wide.png', { fullPage: true, animations: 'disabled' });

    await page.getByText('Тёмная', { exact: true }).click();
    await expect(page.locator('body')).toHaveAttribute('data-theme', 'dark');
    await expect(page).toHaveScreenshot('gallery-dark-wide.png', { fullPage: true, animations: 'disabled' });

    await page.getByText('Узкое окно', { exact: true }).click();
    await expect(page.locator('.gallery')).toHaveClass(/gallery--narrow/);
    await expect(page).toHaveScreenshot('gallery-dark-narrow.png', { fullPage: true, animations: 'disabled' });

    await page.getByText('Светлая', { exact: true }).click();
    await expect(page.locator('body')).not.toHaveAttribute('data-theme', 'dark');
    await expect(page).toHaveScreenshot('gallery-light-narrow.png', { fullPage: true, animations: 'disabled' });
});
