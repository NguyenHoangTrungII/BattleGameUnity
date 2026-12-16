using Battle.Model;

namespace Battle.Actors
{
    /// <summary>Các trạng thái đang có, theo thứ tự được gắn. Thứ tự này quyết định thứ tự tác động nên phải giữ nguyên.</summary>
    public struct StatusSet
    {
        Status[] _ids;
        double[] _sec;
        int _n;
        public int Count => _n;
        public Status IdAt(int k) => _ids[k];
        public double SecondsAt(int k) => _sec[k];

        int Find(Status s)
        {
            for (int k = 0; k < _n; k++)
                if (_ids[k] == s) return k;
            return -1;
        }

        /// <summary>Số giây còn lại, 0 nếu không có.</summary>
        public double this[Status s]
        {
            get
            {
                int k = Find(s);
                return k < 0 ? 0 : _sec[k];
            }
        }

        public bool Has(Status s) => this[s] != 0;
        public bool Contains(Status s) => Find(s) >= 0;

        public void Set(Status s, double seconds)
        {
            int k = Find(s);
            if (k >= 0)
            {
                _sec[k] = seconds;
                return;
            }
            if (_ids == null)
            {
                _ids = new Status[6];
                _sec = new double[6];
            }
            if (_n == _ids.Length)
            {
                System.Array.Resize(ref _ids, _n * 2);
                System.Array.Resize(ref _sec, _n * 2);
            }
            _ids[_n] = s;
            _sec[_n++] = seconds;
        }

        public void Remove(Status s)
        {
            int k = Find(s);
            if (k < 0) return;
            _n--;
            for (; k < _n; k++)
            {
                _ids[k] = _ids[k + 1];
                _sec[k] = _sec[k + 1];
            }
        }

        public void Clear() => _n = 0;
    }
}
