using System.Net;
using System.Text.RegularExpressions;
using BookKiosk.CMS.Services;
using BookKiosk.Domain.Entities;
using BookKiosk.Tests.Backend;
using ImageMagick;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging.Abstractions;

namespace BookKiosk.Tests.Cms;

public sealed class BooksCrossOriginIntegrationTests(DisposableSqlQa sql) : IClassFixture<DisposableSqlQa>
{
    [SqlQaFact]
    public async Task Cms_create_and_edit_persist_retrievable_absolute_cover_without_invalid_upload_mutation()
    {
        int categoryId;
        await using (var setup=sql.Context())
        {
            var category=new Category { Name="Cross origin "+Guid.NewGuid().ToString("N"), IsActive=true };
            setup.Categories.Add(category);
            await setup.SaveChangesAsync();
            categoryId=category.CategoryId;
        }

        using var apiHost=new BooksApiTestHost(sql.ConnectionString,"https://api.bookkiosk.test/");
        using var apiHttp=apiHost.Client("Admin");
        var cmsApi=new CmsApiClient(apiHttp,NullLogger<CmsApiClient>.Instance);
        using var cmsHost=new CrossOriginCmsFactory(cmsApi);
        using var cmsHttp=cmsHost.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress=new Uri("https://cms.bookkiosk.test/"),
            AllowAutoRedirect=false
        });
        cmsHttp.DefaultRequestHeaders.Add("X-Test-Roles","Admin");

        var barcode="CROSS-"+Guid.NewGuid().ToString("N");
        var createToken=await AntiforgeryTokenAsync(cmsHttp,"/Books/Create");
        using (var create=BookForm(barcode,"Cross origin book",categoryId,Png(),"cover.png",createToken))
        {
            var response=await cmsHttp.PostAsync("/Books/Create",create);
            var body=await response.Content.ReadAsStringAsync();
            Assert.True(response.StatusCode==HttpStatusCode.Redirect,
                $"Expected CMS create redirect but received {(int)response.StatusCode}: {body}");
        }

        Book persisted;
        await using (var check=sql.Context())
        {
            persisted=await check.Books.AsNoTracking().SingleAsync(x=>x.Barcode==barcode);
            Assert.NotNull(persisted.ImageUrl);
            Assert.StartsWith("https://api.bookkiosk.test/uploads/books/",persisted.ImageUrl,StringComparison.Ordinal);
            Assert.InRange(persisted.ImageUrl!.Length,1,500);
        }

        using (var image=await apiHttp.GetAsync(persisted.ImageUrl))
        {
            Assert.Equal(HttpStatusCode.OK,image.StatusCode);
            Assert.Equal("image/png",image.Content.Headers.ContentType?.MediaType);
            Assert.NotEmpty(await image.Content.ReadAsByteArrayAsync());
        }

        var editToken=await AntiforgeryTokenAsync(cmsHttp,$"/Books/Edit/{persisted.BookId}");
        using (var invalidEdit=BookForm(barcode,"Must not persist",categoryId,"not-an-image"u8.ToArray(),"bad.png",editToken))
        {
            var response=await cmsHttp.PostAsync($"/Books/Edit/{persisted.BookId}",invalidEdit);
            Assert.Equal(HttpStatusCode.OK,response.StatusCode);
        }

        await using (var final=sql.Context())
        {
            var unchanged=await final.Books.AsNoTracking().SingleAsync(x=>x.BookId==persisted.BookId);
            Assert.Equal("Cross origin book",unchanged.Title);
            Assert.Equal(persisted.ImageUrl,unchanged.ImageUrl);
        }
    }

    private static async Task<string> AntiforgeryTokenAsync(HttpClient client,string path)
    {
        using var response=await client.GetAsync(path);
        response.EnsureSuccessStatusCode();
        var html=await response.Content.ReadAsStringAsync();
        var match=Regex.Match(
            html,
            "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"",
            RegexOptions.CultureInvariant);
        Assert.True(match.Success,$"No antiforgery token was rendered by {path}.");
        return WebUtility.HtmlDecode(match.Groups[1].Value);
    }

    private static MultipartFormDataContent BookForm(
        string barcode,
        string title,
        int categoryId,
        byte[] image,
        string fileName,
        string antiforgeryToken)
    {
        var form=new MultipartFormDataContent();
        form.Add(new StringContent(antiforgeryToken),"__RequestVerificationToken");
        form.Add(new StringContent(barcode),"Barcode");
        form.Add(new StringContent(title),"Title");
        form.Add(new StringContent("QA Author"),"Author");
        form.Add(new StringContent("10000"),"CostPrice");
        form.Add(new StringContent("20000"),"SellingPrice");
        form.Add(new StringContent("0"),"StockQuantity");
        form.Add(new StringContent(categoryId.ToString()),"CategoryId");
        form.Add(new StringContent("true"),"IsActive");
        var file=new ByteArrayContent(image);
        file.Headers.ContentType=new("image/png");
        form.Add(file,"ImageFile",fileName);
        return form;
    }

    private static byte[] Png()
    {
        using var image=new MagickImage(MagickColors.Blue,4,4);
        return image.ToByteArray(MagickFormat.Png);
    }

    private sealed class CrossOriginCmsFactory(ICmsApiClient apiClient) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");
            builder.UseSetting("Cms:UseMockApi","true");
            builder.ConfigureTestServices(services=>
            {
                services.RemoveAll<ICmsApiClient>();
                services.AddSingleton(apiClient);
                services.AddAuthentication("Test")
                    .AddScheme<AuthenticationSchemeOptions,TestAuthHandler>("Test",_=>{});
            });
        }
    }
}
