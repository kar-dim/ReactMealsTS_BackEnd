namespace ReactMeals_WebApi.Services.Interfaces;

public interface IDishImageService
{
    public string ValidateImage(byte[] imageData);
    public void DeleteImage(string fileName);
    public void SaveImage(string fileName, byte[] data);
}
