using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ClssPicLearning.Data
{
    public class LabelItem
    {
        public string LabelName { get; set; }
        public ObservableCollection<string> Images { get; set; } = new ObservableCollection<string>();
    }
}
