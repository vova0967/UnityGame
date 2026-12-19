using UnityEngine;
namespace CityBuilder
{
    public enum PlotResult { Available, Outside, AlreadyOwned, NotAdjacent, InsufficientGold, NotReady, StartupLocked, Overlap }
    public sealed class TerritoryService
    {
        readonly WorldGrid grid;
        public TerritoryService(WorldGrid grid){this.grid=grid;}
        internal void Restore(int count){PurchasedCount=Mathf.Max(0,count);}
        public int Price=>Mathf.Max(0,grid.plotPrice);
        public int PurchasedCount {get;private set;}
        public static Vector2Int PlotFootprint=>new Vector2Int(WorldGrid.PlotSize,WorldGrid.PlotSize);
        public static Vector2Int AlignedAnchor(Vector2Int cell)=>new Vector2Int(Mathf.FloorToInt(cell.x/(float)WorldGrid.PlotSize)*WorldGrid.PlotSize,Mathf.FloorToInt(cell.y/(float)WorldGrid.PlotSize)*WorldGrid.PlotSize);
        public Vector2Int? FindPlot(Vector2Int cell)
        {
            if(!grid.Inside(cell))return null;
            var anchor=AlignedAnchor(cell);return Geometry(anchor)==PlotResult.Available?anchor:(Vector2Int?)null;
        }
        int Contact(Vector2Int anchor)
        {
            int size=WorldGrid.PlotSize,n=0;
            for(int i=0;i<size;i++){if(grid.IsUnlocked(anchor+new Vector2Int(-1,i)))n++;if(grid.IsUnlocked(anchor+new Vector2Int(size,i)))n++;if(grid.IsUnlocked(anchor+new Vector2Int(i,-1)))n++;if(grid.IsUnlocked(anchor+new Vector2Int(i,size)))n++;}
            return n;
        }
        PlotResult Geometry(Vector2Int anchor)
        {
            if(!grid.Ready||grid.Economy!=null&&grid.Economy.GameOver)return PlotResult.NotReady;
            if(!grid.FootprintInside(anchor,PlotFootprint))return PlotResult.Outside;
            if(anchor!=AlignedAnchor(anchor))return PlotResult.Overlap;
            if(grid.Valley?.Owns(anchor)==true||grid.Valley?.state.claims.Exists(c=>c.cell==anchor)==true)return PlotResult.Overlap;
            int size=WorldGrid.PlotSize,owned=0;
            for(int x=0;x<size;x++)for(int y=0;y<size;y++)if(grid.IsUnlocked(anchor+new Vector2Int(x,y)))owned++;
            if(owned==size*size)return PlotResult.AlreadyOwned;
            if(owned>0)return PlotResult.Overlap;
            return Contact(anchor)>0?PlotResult.Available:PlotResult.NotAdjacent;
        }
        public PlotResult Check(Vector2Int anchor)
        {
            var result=Geometry(anchor);if(result!=PlotResult.Available)return result;
            if(!grid.StartupComplete)return PlotResult.StartupLocked;
            return grid.Wallet.CanAfford(Price)?PlotResult.Available:PlotResult.InsufficientGold;
        }
        public PlotResult Buy(Vector2Int anchor)
        {
            var result=Check(anchor);if(result!=PlotResult.Available)return result;
            if(!grid.Wallet.TryDebit(Price))return PlotResult.InsufficientGold;
            grid.UnlockPlot(anchor);grid.Valley?.Bought();PurchasedCount++;grid.Wallet.NotifyChanged();return PlotResult.Available;
        }
        public static string Message(PlotResult result)
        {
            switch(result){case PlotResult.StartupLocked:return "Сначала завершите стартовую цепочку";case PlotResult.Overlap:return "Участок пересекает открытую землю";case PlotResult.Available:return "Участок доступен";case PlotResult.AlreadyOwned:return "Участок уже куплен";case PlotResult.NotAdjacent:return "Участок должен граничить с поселением стороной";case PlotResult.InsufficientGold:return "Недостаточно золота";case PlotResult.Outside:return "За пределами карты";default:return "Территория не готова";}
        }
    }
}
