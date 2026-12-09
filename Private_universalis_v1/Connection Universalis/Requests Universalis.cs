using System.Threading.Tasks;
using System.Collections.Generic;
using System.Net.Http;

namespace Private_universalis_v1
{
    public partial class Main_Window
    {
        HttpClient Http_client = new();

        public async Task<(List<Listing> Listings, List<Recent_Sale> Historical_sales)> Get_listings(string Region, int Item)
        {
            string URL = $"https://universalis.app/api/v2/{Region}/{Item}";

            ApiClient api = new(Http_client);

            try
            {
                Get_Listing_root root = await api.GetAsync<Get_Listing_root>(URL);

                return (root.listings, root.recentHistory);
            }
            catch
            {

            }

            return (new(), new());
            
        }
    }
}
