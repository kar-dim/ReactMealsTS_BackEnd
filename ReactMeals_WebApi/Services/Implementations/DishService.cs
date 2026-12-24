using Microsoft.EntityFrameworkCore;
using ReactMeals_WebApi.Common;
using ReactMeals_WebApi.DTO;
using ReactMeals_WebApi.Models;
using ReactMeals_WebApi.Repositories;
using ReactMeals_WebApi.Services.Interfaces;

namespace ReactMeals_WebApi.Services.Implementations;

public class DishService(DishRepository dishRepo, IDishesCacheService cache, IDishImageService imageService) : IDishService
{
    private const decimal MinDishPrice = 0.01m;
    private const decimal MaxDishPrice = 256.00m;
    private const int MaxDescriptionLength = 1_000;
    private const int MaxExtendedInfoLength = 10_000;
    private const int MaxBase64StringLength = 7_000_000;
    private const int MaxImageSizeBytes = 5_000_000;

    // Only one admin change runs at a time. This keeps the database and the cache in sync
    private static readonly SemaphoreSlim WriteLock = new(1, 1);

    // Adds a new dish
    public Task<Result<Dish>> AddDishAsync(AddDishDTO dto) => RunExclusiveAsync(() => SaveDishAsync(dto, null));

    // Changes a dish. If you don't send an image, the old one stays
    public Task<Result<Dish>> UpdateDishAsync(AddDishDTOWithId dto) => RunExclusiveAsync(async () =>
    {
        var existingDish = cache.GetDishById(dto.DishId);
        return existingDish == null
            ? Result<Dish>.Failure(ErrorKind.NotFound, ErrorMessages.DishNotFound)
            : await SaveDishAsync(dto, existingDish);
    });

    // Deletes a dish and its image
    public Task<Result<Dish>> DeleteDishAsync(int id) => RunExclusiveAsync(async () =>
    {
        var dish = cache.GetDishById(id);
        if (dish == null)
            return Result<Dish>.Failure(ErrorKind.NotFound, ErrorMessages.DishNotFound);
        if (await dishRepo.HasOrdersAsync(id))
            return Result<Dish>.Failure(ErrorKind.Conflict, ErrorMessages.DishHasOrders);

        try
        {
            await dishRepo.RemoveAsync(dish);
        }
        catch (DbUpdateConcurrencyException)
        {
            return ForgetMissingDish(id);
        }
        catch (DbUpdateException)
        {
            // Maybe someone ordered it just now, after our check
            if (await dishRepo.HasOrdersAsync(id))
                return Result<Dish>.Failure(ErrorKind.Conflict, ErrorMessages.DishHasOrders);
            throw;
        }
        cache.DeleteCacheEntry(id);
        await DeleteImageIfUnusedAsync(dish.Dish_url);
        return Result<Dish>.Success(dish);
    });

    // existingDish is null when the dish is new
    private async Task<Result<Dish>> SaveDishAsync(AddDishDTO dto, Dish existingDish)
    {
        var isNew = existingDish == null;
        var name = dto.DishName?.Trim();
        if (string.IsNullOrEmpty(name) || name.Length > Dish.MaxNameLength)
            return Result<Dish>.Failure(ErrorKind.Validation, ErrorMessages.BadDishNameRequest);
        if (dto.DishDescription?.Length > MaxDescriptionLength || dto.DishExtendedInfo?.Length > MaxExtendedInfoLength)
            return Result<Dish>.Failure(ErrorKind.Validation, ErrorMessages.DishTextTooLong);
        if (!IsValidPrice(dto.Price))
            return Result<Dish>.Failure(ErrorKind.Validation, ErrorMessages.BadDishPriceRequest);
        var sameName = cache.GetDishByName(name);
        if (sameName != null && sameName.DishId != existingDish?.DishId)
            return Result<Dish>.Failure(ErrorKind.Conflict, ErrorMessages.DishNameTaken);

        var fileName = existingDish?.Dish_url;
        byte[] imageBytes = null;
        if (isNew || !string.IsNullOrWhiteSpace(dto.DishImageBase64))
        {
            fileName = GenerateDishFilename(dto.DishImageBase64, out imageBytes);
            if (fileName == null)
                return Result<Dish>.Failure(ErrorKind.Validation, ErrorMessages.BadDishImageRequest);
        }

        var dish = new Dish
        {
            DishId = existingDish?.DishId ?? 0,
            Dish_name = name,
            Dish_description = dto.DishDescription,
            Price = dto.Price,
            Dish_extended_info = dto.DishExtendedInfo,
            Dish_url = fileName
        };

        try
        {
            if (imageBytes != null)
                imageService.SaveImage(fileName, imageBytes);
            await (isNew ? dishRepo.AddAsync(dish) : dishRepo.UpdateAsync(dish));
        }
        catch (Exception ex)
        {
            if (imageBytes != null)
                imageService.DeleteImage(fileName);
            if (ex is DbUpdateConcurrencyException)
                return ForgetMissingDish(existingDish.DishId);
            // Maybe someone added this name straight to the database
            if (ex is DbUpdateException && await dishRepo.IsNameTakenAsync(name, existingDish?.DishId ?? 0))
                return Result<Dish>.Failure(ErrorKind.Conflict, ErrorMessages.DishNameTaken);
            throw;
        }

        if (isNew)
        {
            cache.AddCacheEntry(dish);
        }
        else
        {
            cache.UpdateCacheEntry(dish);
            if (imageBytes != null)
                await DeleteImageIfUnusedAsync(existingDish.Dish_url);
        }
        return Result<Dish>.Success(dish);
    }

    // For when someone deleted the dish straight from the database
    private Result<Dish> ForgetMissingDish(int id)
    {
        cache.DeleteCacheEntry(id);
        return Result<Dish>.Failure(ErrorKind.NotFound, ErrorMessages.DishNotFound);
    }

    private async Task DeleteImageIfUnusedAsync(string fileName)
    {
        if (!string.IsNullOrWhiteSpace(fileName) && !await dishRepo.IsImageUsedAsync(fileName))
            imageService.DeleteImage(fileName);
    }

    private static async Task<T> RunExclusiveAsync<T>(Func<Task<T>> action)
    {
        await WriteLock.WaitAsync();
        try
        {
            return await action();
        }
        finally
        {
            WriteLock.Release();
        }
    }

    private static bool IsValidPrice(decimal price) =>
        price is >= MinDishPrice and <= MaxDishPrice && decimal.Round(price, 2) == price;

    // Gives back null if the image is not valid
    private string GenerateDishFilename(string dishB64, out byte[] imageBytes)
    {
        imageBytes = null;
        if (string.IsNullOrWhiteSpace(dishB64) || dishB64.Length > MaxBase64StringLength)
            return null;
        try
        {
            imageBytes = Convert.FromBase64String(dishB64);
        }
        catch (FormatException)
        {
            return null;
        }
        var extension = imageBytes.Length > MaxImageSizeBytes ? null : imageService.ValidateImage(imageBytes);
        return extension == null ? null : $"{Guid.NewGuid():N}.{extension}";
    }
}
