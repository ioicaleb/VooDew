

namespace VooDew.Objects.CustomEventContexts;

public class Shipped: CustomEventContext
{
    public override string Description {get {return "Farmer has shipped a specified item a specified minimum amount of times";}}
    public override List<string> RequiredContext {get {return new() {"Item Name", "Amount Shipped"};}}
    public int AmountShipped = 0;
    public string ItemShipped = "";
    public override List<string> Options {get
        {
            List<string> options = new();
            foreach(KeyValuePair<string, int> item in Dictionaries.ItemNameToId)
            {
                options.Add(item.Key);
            }
            return options;
        }
    }

    public override void HandleRequiredContext(string[] args)
    {
        //Prompt for ID
        ItemShipped = "";
        AmountShipped = 0;
    }

}
