using System.Collections.Generic;
namespace CityBuilder
{
    internal sealed class RouteHeap
    {
        struct Item{public int id;public float cost;}
        readonly List<Item> heap=new List<Item>();
        public int Count=>heap.Count;
        public void Clear()=>heap.Clear();
        public void Push(int id,float cost){var item=new Item{id=id,cost=cost};int i=heap.Count;heap.Add(item);while(i>0){int p=(i-1)/2;if(heap[p].cost<=cost)break;heap[i]=heap[p];i=p;}heap[i]=item;}
        public int Pop(out float cost){var first=heap[0];var tail=heap[heap.Count-1];heap.RemoveAt(heap.Count-1);if(heap.Count>0){int i=0;while(i*2+1<heap.Count){int c=i*2+1;if(c+1<heap.Count&&heap[c+1].cost<heap[c].cost)c++;if(heap[c].cost>=tail.cost)break;heap[i]=heap[c];i=c;}heap[i]=tail;}cost=first.cost;return first.id;}
    }
}
